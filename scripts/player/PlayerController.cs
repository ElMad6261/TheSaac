using Godot;

/// <summary>
/// Isaac en vista 2.5D (cámara fija desde arriba, estilo The Binding of Isaac).
/// Imita las 4 direcciones del spritesheet original (frente, izquierda, derecha, espalda), con
/// CUERPO y CABEZA independientes, igual que en el juego real:
/// - WASD (move_forward, move_back, move_left, move_right) mueve el cuerpo según la pantalla.
///   El cuerpo solo mira a 4 direcciones (arriba/abajo/izquierda/derecha de la pantalla), nunca en
///   diagonal: en diagonal manda el eje horizontal (como el original, que camina "de lado").
///   Parado, el cuerpo vuelve a mirar de frente (hacia la cámara).
/// - La cabeza también mira solo a 4 direcciones:
///     1) hacia donde apuntan las FLECHAS (look_*), si hay alguna apretada (dirección de disparo);
///     2) si no, hacia donde camina el cuerpo;
///     3) si está quieto, de frente.
///   Así salen las combinaciones del original: caminar hacia arriba mirando hacia abajo (espalda +
///   cara), caminar a la derecha mirando a la izquierda, quieto mirando hacia arriba (cuerpo de
///   frente + nuca), etc.
/// - De perfil la cabeza gira los 90° completos, sin más giros (así conserva su forma redonda). La cara
///   es un dibujo pegado sobre la cabeza, no geometría: un atlas de pixel art con una celda por
///   dirección y expresión (ver CaraIsaac). Se le pasa la dirección con MirarHacia.
/// - La cabeza siempre está inclinada hacia atrás RESPECTO A LA CÁMARA (eje X del mundo), no respecto
///   a sí misma: así compensa la cámara alta igual mire a donde mire (antes se inclinaba sobre su eje
///   local, y de perfil eso la ladeaba de costado en la pantalla).
/// - Reproduce "Caminar" (en movimiento), "Quieto" (parado) o "Herido" (pose de daño, la pide PlayerHurt
///   con MostrarHerido). Las tres vienen de assets/blend/isaac.blend (tools/blender/animar_isaac.py).
///   Durante la pose de daño, además, la cara cambia a la expresión de daño (nodo Cara, CaraIsaac.cs).
/// - El ratón no se usa: la cámara es de la sala (RoomCamera), no del jugador.
///
/// Escena: scenes/player/jugador.tscn = CharacterBody3D (este script) + Colision (cápsula) + Modelo → Isaac.
/// Capas: el cuerpo está en la capa 2 (Jugador) y choca solo con la capa 1 (Mundo).
/// </summary>
public partial class PlayerController : CharacterBody3D
{
	// Valores que se ajustan desde el Inspector, sin tocar el código.

	/// <summary>Velocidad al caminar, en metros por segundo.</summary>
	[Export] public float Speed { get; set; } = 4.0f;

	/// <summary>Cuánto sube la velocidad por segundo al arrancar (m/s²). Más alto = arranca más seco.</summary>
	[Export] public float Acceleration { get; set; } = 25.0f;

	/// <summary>Cuánto baja la velocidad por segundo al soltar las teclas (m/s²). Más alto = frena más seco.</summary>
	[Export] public float Deceleration { get; set; } = 35.0f;

	/// <summary>
	/// Qué tan rápido gira el cuerpo hacia una de sus 4 direcciones. Alto a propósito: en el original el
	/// cambio de dirección es instantáneo (cambia de sprite); aquí dura un par de cuadros.
	/// </summary>
	[Export] public float TurnSpeed { get; set; } = 25.0f;

	/// <summary>Ciclos de caminata por segundo al ir a velocidad máxima (un ciclo = dos pasos).</summary>
	[Export] public float WalkAnimSpeed { get; set; } = 3.0f;

	/// <summary>Qué tan rápido gira la cabeza hacia su dirección. Alto por la misma razón que TurnSpeed.</summary>
	[Export] public float HeadTurnSpeed { get; set; } = 25.0f;

	/// <summary>
	/// Tamaño de la cabeza respecto al modelo original (1 = tamaño de Blender, sin cambios).
	/// Por debajo de ~0.85 la cara se deforma (los ojos quedan enormes para la cabeza).
	/// </summary>
	[Export(PropertyHint.Range, "0.8,1.1,0.01")] public float HeadScale { get; set; } = 0.9f;

	/// <summary>
	/// Grados que la cabeza está SIEMPRE echada hacia atrás respecto a la cámara (la coronilla se aleja
	/// de la cámara), para que con la cámara en alto se vea la cara y no solo la coronilla. Se aplica
	/// sobre el eje X del mundo, así que vale igual de frente, de perfil y de espaldas: de espaldas se
	/// ve más la nuca, nunca la cara.
	/// Techo probado: HeadTiltBase + HurtHeadTilt ≲ 48-50° con el Pitch de cámara actual (65°).
	/// </summary>
	[Export] public float HeadTiltBase { get; set; } = 30.0f;

	/// <summary>Grados EXTRA (sobre HeadTiltBase) que la cabeza se echa hacia atrás en la pose de daño.</summary>
	[Export] public float HurtHeadTilt { get; set; } = 12.0f;

	// Segundos que dura el fundido al cambiar entre "Quieto" y "Caminar".
	private const double AnimationBlend = 0.15;

	private Node3D _model;
	private AnimationPlayer _animation;  // reproduce "Caminar", "Quieto" y "Herido" (vienen dentro del modelo de Isaac)
	private Skeleton3D _skeleton;        // esqueleto del modelo: de aquí se gira la cabeza
	private int _headBone = -1;          // índice del hueso "Head" (-1 = no se encontró)
	private int _neckBone = -1;          // padre de Head (Neck): hace falta para pasar giros del mundo a giros locales
	private Quaternion _headRest;        // rotación del hueso Head en reposo (mirando al frente)
	private float _headAngle;            // hacia dónde mira la cabeza, en el MUNDO (radianes, 0 = +Z = hacia la cámara)
	private float _headTilt;             // inclinación actual de la cabeza hacia atrás, en radianes
	private double _hurtTime;            // segundos que le quedan a la pose de daño (0 = no está herido)
	private CaraIsaac _cara;             // expresiones de la cara (nodo hermano "Cara"); puede no estar

	public override void _Ready()
	{
		_model = GetNode<Node3D>("Modelo");

		// El modelo importado de Blender trae su AnimationPlayer y su Skeleton3D. Se buscan por nombre
		// (en vez de una ruta fija) para que no se rompa si en Blender cambia la jerarquía.
		// El tercer argumento en false hace falta porque son hijos de una escena instanciada.
		_animation = _model.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
		_skeleton = _model.FindChild("Skeleton3D", true, false) as Skeleton3D;

		if (_skeleton != null)
		{
			_headBone = _skeleton.FindBone("Head");
			if (_headBone >= 0)
			{
				_headRest = _skeleton.GetBoneRest(_headBone).Basis.GetRotationQuaternion();
				_neckBone = _skeleton.GetBoneParent(_headBone);
			}
		}

		if (_animation == null || _headBone < 0)
		{
			GD.PushWarning("PlayerController: el modelo no trae AnimationPlayer o el hueso Head; sin animación o sin giro de cabeza.");
		}

		// Arranca mirando de frente (cuerpo y cabeza).
		_headAngle = ScreenAngle(Vector2.Down);
		_model.Rotation = new Vector3(0, _headAngle, 0);

		_cara = GetNodeOrNull<CaraIsaac>("Cara");

		AplicarSombreadoSimple();
	}

	/// <summary>
	/// Pone el sombreado de todas las mallas de Isaac (cuerpo y cada pieza de la cara) en "sin iluminar" (unshaded). Con el sombreado normal
	/// (el Principled BSDF que trae isaac.blend) la cabeza se veia como una esfera de plastico brillante:
	/// bajo la camara de la sala le cruzaba un degradado suave de luz a sombra que, sumado a lo redondo
	/// de la cabeza, la hacia ver como una bola lisa en vez de un personaje con un dibujo plano y simple
	/// (el "sombreado simple" que pedia el guion original). Quitar el degradado (unshaded) deja el color
	/// de cada parte intacto pero sin esa iluminacion, y el contorno negro pasa a notarse mucho mas.
	/// Se hace aca y no en el .blend porque "unshaded" es un modo de Godot (BaseMaterial3D.ShadingMode)
	/// sin equivalente en el Principled BSDF de Blender: tocarlo alla se perderia en cada reexportado.
	/// Se duplica el material que ya trae el modelo (no uno nuevo) para no perder su color base ni tener
	/// que repetirlo aqui; solo se le cambia el modo de sombreado.
	/// </summary>
	private void AplicarSombreadoSimple()
	{
		// Todas las mallas del modelo: el cuerpo y las piezas de la cara (ojos, boca, lágrimas y las de la
		// cara de daño, que arrancan ocultas pero necesitan el mismo sombreado para cuando se muestren).
		foreach (Node nodo in _model.FindChildren("*", "MeshInstance3D", true, false))
		{
			var malla = (MeshInstance3D)nodo;
			if (malla.Mesh == null)
			{
				continue;
			}

			int superficies = malla.Mesh.GetSurfaceCount();
			for (int i = 0; i < superficies; i++)
			{
				if (malla.GetActiveMaterial(i) is not BaseMaterial3D original)
				{
					continue;
				}

				var plano = (StandardMaterial3D)original.Duplicate();
				plano.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
				malla.SetSurfaceOverrideMaterial(i, plano);
			}
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		Vector3 velocity = Velocity;

		// Gravedad: solo mientras está en el aire. GetGravity() devuelve la del proyecto
		// (o la de un Area3D que la cambie, si algún día se usa una).
		if (!IsOnFloor())
		{
			velocity += GetGravity() * dt;
		}

		// Teclas -> vector 2D: X = izquierda/derecha, Y = arriba/abajo de la pantalla.
		// GetVector ya limita el largo a 1, así que en diagonal no se camina más rápido.
		Vector2 moveInput = Input.GetVector("move_left", "move_right", "move_forward", "move_back");

		// De pantalla a mundo: con la cámara mirando al norte (lo normal), W = -Z.
		// El MOVIMIENTO sí va en diagonal; solo la orientación del modelo se limita a 4 direcciones.
		Vector3 direction = ScreenToWorld(moveInput);

		// La velocidad horizontal se acerca poco a poco a la deseada: sin tirones al arrancar ni al frenar.
		// La vertical (Y) no se toca aquí: es de la gravedad.
		Vector3 horizontal = new Vector3(velocity.X, 0, velocity.Z);
		float change = (moveInput == Vector2.Zero ? Deceleration : Acceleration) * dt;
		horizontal = horizontal.MoveToward(direction * Speed, change);
		velocity.X = horizontal.X;
		velocity.Z = horizontal.Z;

		// Cuerpo: una de las 4 direcciones de la pantalla según WASD; parado, de frente a la cámara.
		// Durante la pose de daño mira de frente pase lo que pase (la pose de daño solo existe de frente).
		// 1 - e^(-k·dt) da un giro suave que se ve igual a cualquier cantidad de cuadros por segundo.
		Vector2 bodyDir = _hurtTime > 0 || moveInput == Vector2.Zero ? Vector2.Down : Cardinal(moveInput);
		float targetAngle = ScreenAngle(bodyDir);
		float weight = 1.0f - Mathf.Exp(-TurnSpeed * dt);
		_model.Rotation = new Vector3(0, Mathf.LerpAngle(_model.Rotation.Y, targetAngle, weight), 0);

		Velocity = velocity;
		// Mueve el cuerpo y lo hace deslizar contra muros y obstáculos en vez de quedarse pegado.
		MoveAndSlide();
	}

	/// <summary>Muestra la pose de daño durante esos segundos. Lo llama PlayerHurt cuando Isaac pierde vida.</summary>
	public void MostrarHerido(float segundos)
	{
		_hurtTime = segundos;
	}

	// La animación y la cabeza son solo visuales: van en _Process (cada cuadro dibujado), no en la física.
	public override void _Process(double delta)
	{
		if (_hurtTime > 0)
		{
			_hurtTime -= delta;
		}

		UpdateAnimation();
		UpdateHead((float)delta);
	}

	// Pasa un vector de pantalla (X = derecha, Y = abajo) a una dirección del mundo.
	// "Arriba de la pantalla" depende de hacia dónde mira la cámara: se gira el vector con el giro
	// horizontal de la cámara activa.
	private Vector3 ScreenToWorld(Vector2 screen)
	{
		Camera3D camera = GetViewport().GetCamera3D();
		float cameraYaw = camera != null ? camera.GlobalRotation.Y : 0.0f;
		return new Vector3(screen.X, 0, screen.Y).Rotated(Vector3.Up, cameraYaw);
	}

	// Ángulo del mundo (alrededor de Y) que corresponde a una dirección de pantalla.
	// El modelo de Isaac mira hacia +Z, por eso es Atan2(x, z).
	private float ScreenAngle(Vector2 screen)
	{
		Vector3 world = ScreenToWorld(screen);
		return Mathf.Atan2(world.X, world.Z);
	}

	// Reduce cualquier dirección de pantalla a una de las 4 del sprite original.
	// En diagonal (o empate) gana la horizontal, como el original al caminar en diagonal.
	private static Vector2 Cardinal(Vector2 screen)
	{
		return Mathf.Abs(screen.X) >= Mathf.Abs(screen.Y)
			? new Vector2(Mathf.Sign(screen.X), 0)
			: new Vector2(0, Mathf.Sign(screen.Y));
	}

	// Cuerpo: "Quieto" parado, "Caminar" en movimiento, con la cadencia atada a la velocidad real.
	private void UpdateAnimation()
	{
		if (_animation == null)
		{
			return;
		}

		// Rapidez horizontal real (sin la caída). Casi cero = parado.
		float speed = new Vector2(Velocity.X, Velocity.Z).Length();
		bool walking = speed > 0.1f;
		string wanted = walking ? "Caminar" : "Quieto";

		// La pose de daño manda sobre las otras dos mientras dura (a su velocidad normal).
		bool hurt = _hurtTime > 0;
		if (hurt)
		{
			wanted = "Herido";
		}

		// La cara acompaña a la pose: expresión de daño mientras dura, normal el resto del tiempo.
		var expresion = hurt ? CaraIsaac.Expresion.Herido : CaraIsaac.Expresion.Normal;
		if (_cara != null && _cara.Actual != expresion)
		{
			_cara.Mostrar(expresion);
		}

		// Play con fundido: al cambiar de animación las poses se mezclan en vez de saltar de una a otra.
		if (_animation.CurrentAnimation != wanted)
		{
			_animation.Play(wanted, AnimationBlend);
		}

		// Al caminar, el ciclo va más rápido cuanto más rápido va Isaac (WalkAnimSpeed ciclos/s a velocidad máxima).
		_animation.SpeedScale = walking && !hurt ? WalkAnimSpeed * Mathf.Clamp(speed / Speed, 0.5f, 1.5f) : 1.0f;
	}

	// Cabeza: 4 direcciones, independiente del cuerpo. El hueso Head no tiene animación,
	// así que lo único que lo mueve es este código.
	private void UpdateHead(float dt)
	{
		if (_headBone < 0)
		{
			return;
		}

		// Prioridad: flechas (disparo) > hacia donde camina > de frente.
		Vector2 lookInput = Input.GetVector("look_left", "look_right", "look_forward", "look_back");
		Vector2 moveInput = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
		Vector2 source = lookInput != Vector2.Zero ? lookInput
			: moveInput != Vector2.Zero ? moveInput
			: Vector2.Down;
		// La pose de daño es solo de frente, como en el original: mientras dura, la cabeza mira hacia
		// la cámara (igual que con S) aunque se esté apuntando o caminando hacia un lado.
		Vector2 headDir = _hurtTime > 0 ? Vector2.Down : Cardinal(source);

		float targetAngle = ScreenAngle(headDir);

		// La dirección de la cabeza se suaviza en el MUNDO (no respecto al cuerpo): así llega a su
		// sitio aunque el cuerpo esté girando al mismo tiempo, sin quedarse "arrastrada" por él.
		float weight = 1.0f - Mathf.Exp(-HeadTurnSpeed * dt);
		_headAngle = Mathf.LerpAngle(_headAngle, targetAngle, weight);
		float yaw = Mathf.Wrap(_headAngle - _model.Rotation.Y, -Mathf.Pi, Mathf.Pi);

		float targetTilt = Mathf.DegToRad(HeadTiltBase + (_hurtTime > 0 ? HurtHeadTilt : 0.0f));
		_headTilt = Mathf.Lerp(_headTilt, targetTilt, weight);

		// La cara es un dibujo, no geometría (ver CaraIsaac): solo se le dice hacia dónde mira la
		// cabeza y él elige la celda del atlas. Hacia el fondo la celda está vacía: se ve la nuca.
		_cara?.MirarHacia(
			headDir.X < 0 ? CaraIsaac.Direccion.Izquierda
			: headDir.X > 0 ? CaraIsaac.Direccion.Derecha
			: headDir.Y < 0 ? CaraIsaac.Direccion.Espaldas
			: CaraIsaac.Direccion.Frente);

		// 1) Giro de la cabeza respecto al cuerpo, en el espacio local del hueso (desde el reposo).
		Quaternion localYaw = _headRest * new Quaternion(Vector3.Up, yaw);

		// 2) Inclinación hacia atrás respecto a la CÁMARA: giro alrededor de la horizontal de la pantalla
		//    (eje X de la cámara), con la coronilla alejándose de la cámara (ángulo negativo). Ese eje se pasa
		//    al espacio del esqueleto (que gira con el cuerpo), se aplica sobre la orientación de la cabeza en
		//    ese espacio y el resultado se vuelve a pasar a local (respecto a Neck), que es lo que pide
		//    SetBonePoseRotation.
		Camera3D camera = GetViewport().GetCamera3D();
		Vector3 cameraRight = camera != null ? camera.GlobalBasis.X : Vector3.Right;
		Vector3 tiltAxis = (_skeleton.GlobalBasis.Orthonormalized().Inverse() * cameraRight).Normalized();
		Quaternion neck = _neckBone >= 0
			? _skeleton.GetBoneGlobalPose(_neckBone).Basis.Orthonormalized().GetRotationQuaternion()
			: Quaternion.Identity;
		Quaternion headInSkeleton = new Quaternion(tiltAxis, -_headTilt) * (neck * localYaw);
		_skeleton.SetBonePoseRotation(_headBone, (neck.Inverse() * headInSkeleton).Normalized());

		// Tamaño de la cabeza: escalar el hueso Head encoge la cabeza (y la cara, que va pegada a él)
		// desde la base del cuello, sin tocar el modelo de Blender.
		_skeleton.SetBonePoseScale(_headBone, Vector3.One * HeadScale);
	}
}
