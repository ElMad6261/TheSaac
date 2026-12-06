using Godot;

/// <summary>
/// Cámara 2.5D estilo The Binding of Isaac: fija, mirando hacia el norte (-Z) desde arriba,
/// encuadra la sala donde está Isaac. Cuando Isaac entra a otra sala (GameEvents.RoomEntered),
/// se desliza hasta ella.
///
/// También despeja lo que queda entre la cámara y la sala (el lado sur), para que la pared de abajo no tape a
/// Isaac, como en el juego original:
/// - El muro sur de la propia sala (con sus pilares de esquina y su puerta) se ve "rebajado": sus modelos se
///   aplastan en altura hasta SouthWallHeight. Así la sala sigue cerrada abajo, con la misma piedra que las
///   otras paredes, y los muros de los costados no quedan cortados en el aire.
/// - Lo demás que haya en esa franja (el muro norte de la sala vecina, en los niveles hechos a mano) pasa a
///   "solo sombra": no se ve, pero sigue dando sombra.
/// Las colisiones no cambian: el muro rebajado sigue siendo un muro entero para Isaac.
///
/// Marco oscuro: como la pantalla es más ancha que la sala, a los lados se alcanzaba a ver lo de afuera
/// (pasillos, puertas de la sala vecina). Igual que en Isaac, todo lo que queda fuera de los muros de la
/// sala actual se tapa con un color oscuro: cuatro rectángulos 2D que se recalculan cada fotograma
/// proyectando las esquinas de la sala a la pantalla (así acompañan el deslizamiento entre salas).
///
/// Proyección: ortográfica siempre (sin perspectiva, sin la "cuña" que juntaba las paredes en diagonal
/// hacia el fondo). El tamaño del encuadre (Size) no es un número fijo: se recalcula en cada sala a
/// partir de HalfSize y de WallHeight, para que la zona jugable llene la pantalla aunque cambie el
/// tamaño de la sala.
/// </summary>
public partial class RoomCamera : Camera3D
{
	/// <summary>Grupo de lo que la cámara puede esconder: muros, pilares, puertas y antorchas de las paredes.</summary>
	public const string WallGroup = "muros";

	/// <summary>Inclinación hacia abajo, en grados (90 = vista desde arriba del todo). Rango recomendado: 60-70.</summary>
	[Export(PropertyHint.Range, "30,90,1")]
	public float Pitch { get; set; } = 65.0f;

	/// <summary>Distancia de la cámara al punto que encuadra, en metros. Con proyección ortográfica no cambia
	/// el tamaño en pantalla: solo tiene que ser grande para que nada quede delante del plano cercano.</summary>
	[Export] public float Distance { get; set; } = 17.0f;

	/// <summary>Punto que se encuadra, relativo al centro de la sala. Subirlo o moverlo al norte (-Z) muestra más pared de arriba.</summary>
	[Export] public Vector3 FocusOffset { get; set; } = new Vector3(0, 0.5f, -0.3f);

	/// <summary>Altura de las paredes del kit, en metros (ver BoxShape3D de scenes/rooms/modulos/muro.tscn).
	/// Sirve para calcular cuánto encuadre vertical hace falta para que no se corten.</summary>
	[Export] public float WallHeight { get; set; } = 2.7f;

	/// <summary>Metros de margen horizontal más allá del interior de la sala (HalfSize.X), para que entren
	/// los pilares de las esquinas sin quedar pegados al borde de la pantalla.</summary>
	[Export] public float WallMargin { get; set; } = 0.5f;

	/// <summary>Margen general del encuadre: 1.0 deja la zona jugable tocando el borde de la pantalla;
	/// un poco más (ej. 1.12) da algo de aire sin perder tamaño.</summary>
	[Export] public float FrameMargin { get; set; } = 1.12f;

	/// <summary>Segundos que tarda en deslizarse de una sala a otra.</summary>
	[Export] public float TransitionTime { get; set; } = 0.4f;

	/// <summary>Metros al sur del borde interior de la sala que se esconden: alcanza su muro sur y el muro norte de la sala vecina.</summary>
	[Export] public float CutawayDepth { get; set; } = 1.6f;

	/// <summary>Altura a la que se ve rebajado el muro sur de la sala actual (m). 0 = no se ve.</summary>
	[Export] public float SouthWallHeight { get; set; } = 0.4f;

	/// <summary>Grosor de los muros del kit (m): lo que ocupa el muro sur rebajado en el fondo de la sala.</summary>
	[Export] public float WallThickness { get; set; } = 0.5f;

	/// <summary>Tapa con este color lo que queda fuera de los muros de la sala actual. Desactivar para ver todo.</summary>
	[Export] public bool DarkFrame { get; set; } = true;

	/// <summary>Color del marco oscuro (el mismo fondo del sótano).</summary>
	[Export] public Color DarkFrameColor { get; set; } = new Color(0.02f, 0.016f, 0.014f);

	private Tween _tween;
	private ColorRect[] _marco;   // arriba, abajo, izquierda, derecha
	private bool _hasRoom;
	private Room _actual;

	public override void _Ready()
	{
		Projection = ProjectionType.Orthogonal;        // sin perspectiva: paredes y ejes paralelos, como el original
		RotationDegrees = new Vector3(-Pitch, 0, 0);   // mira hacia el norte (-Z), inclinada hacia abajo
		GameEvents.Instance.RoomEntered += OnRoomEntered;

		// Capa -1: encima del 3D pero debajo del HUD, el minimapa y los avisos.
		CanvasLayer capa = new CanvasLayer { Name = "MarcoOscuro", Layer = -1 };
		AddChild(capa);
		_marco = new ColorRect[4];
		for (int i = 0; i < 4; i++)
		{
			_marco[i] = new ColorRect { Color = DarkFrameColor, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
			capa.AddChild(_marco[i]);
		}
	}

	public override void _Process(double delta)
	{
		ActualizarMarco();
	}

	// Rectángulo de la sala en pantalla: de la esquina de arriba del muro norte (lo más alto que se ve) a la
	// base del muro sur por fuera (lo más bajo), y de muro oeste a muro este por fuera. Fuera de eso, oscuro.
	private void ActualizarMarco()
	{
		bool mostrar = DarkFrame && _actual != null && IsInstanceValid(_actual);
		foreach (ColorRect r in _marco)
		{
			r.Visible = mostrar;
		}
		if (!mostrar)
		{
			return;
		}

		Vector3 c = _actual.GlobalPosition;
		float ex = _actual.HalfSize.X + WallThickness + 0.1f;   // + el contorno negro de los pisos generados
		float ez = _actual.HalfSize.Y + WallThickness;
		Vector2 arribaIzq = UnprojectPosition(c + new Vector3(-ex, WallHeight + 0.15f, -ez - 0.1f));
		Vector2 abajoDer = UnprojectPosition(c + new Vector3(ex, 0f, ez));
		Vector2 pantalla = GetViewport().GetVisibleRect().Size;

		float arriba = Mathf.Max(arribaIzq.Y, 0f), abajo = Mathf.Min(abajoDer.Y, pantalla.Y);
		float izq = Mathf.Max(arribaIzq.X, 0f), der = Mathf.Min(abajoDer.X, pantalla.X);
		Rect(_marco[0], 0, 0, pantalla.X, arriba);
		Rect(_marco[1], 0, abajo, pantalla.X, pantalla.Y - abajo);
		Rect(_marco[2], 0, arriba, izq, abajo - arriba);
		Rect(_marco[3], der, arriba, pantalla.X - der, abajo - arriba);
	}

	private static void Rect(ColorRect r, float x, float y, float ancho, float alto)
	{
		r.Position = new Vector2(x, y);
		r.Size = new Vector2(Mathf.Max(ancho, 0f), Mathf.Max(alto, 0f));
	}

	public override void _ExitTree()
	{
		// Al cerrar el juego el autoload puede irse antes que la cámara: solo se desconecta si sigue vivo.
		if (IsInstanceValid(GameEvents.Instance))
		{
			GameEvents.Instance.RoomEntered -= OnRoomEntered;
		}
	}

	/// <summary>La próxima sala aparece de golpe, sin deslizarse (al empezar un piso nuevo).</summary>
	public void Reiniciar()
	{
		_tween?.Kill();
		_hasRoom = false;
	}

	private void OnRoomEntered(Room room)
	{
		// En los pisos generados la sala se anuncia al empezar a cruzar el pasillo y otra vez al llegar:
		// la segunda no debe reiniciar el deslizamiento.
		if (_hasRoom && room == _actual)
		{
			return;
		}
		_actual = room;

		Vector3 target = PositionFor(room);
		float targetSize = SizeFor(room);
		_tween?.Kill();   // si iba a otra sala, se cancela y sale desde donde está

		if (!_hasRoom)
		{
			// Primera sala del nivel: aparece ahí directamente, sin deslizarse.
			GlobalPosition = target;
			Size = targetSize;
			_hasRoom = true;
		}
		else
		{
			_tween = CreateTween();
			_tween.TweenProperty(this, "global_position", target, TransitionTime)
				.SetTrans(Tween.TransitionType.Sine)
				.SetEase(Tween.EaseType.InOut);
			// En paralelo, por si la sala vecina es de otro tamaño: el encuadre cambia a la vez que se desliza.
			_tween.Parallel().TweenProperty(this, "size", targetSize, TransitionTime)
				.SetTrans(Tween.TransitionType.Sine)
				.SetEase(Tween.EaseType.InOut);
		}

		UpdateCutaway(room);
	}

	/// <summary>Dónde va la cámara para encuadrar la sala: hacia atrás (sur, +Z) y hacia arriba del punto de enfoque.</summary>
	private Vector3 PositionFor(Room room)
	{
		float pitch = Mathf.DegToRad(Pitch);
		Vector3 backAndUp = new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch));
		// El encuadre crece hacia abajo para que entre el muro sur rebajado: el punto de enfoque baja (al sur)
		// la mitad de lo que crece, así el borde de arriba queda donde estaba.
		Vector3 bajarEnfoque = new Vector3(0, 0, SouthWallExtra() / 2f / Mathf.Sin(pitch));
		return room.GlobalPosition + FocusOffset + bajarEnfoque + backAndUp * Distance;
	}

	/// <summary>
	/// Tamaño ortográfico (alto total del encuadre, en metros) que hace falta para que quepan la sala y
	/// sus paredes, sin recortes.
	///
	/// La cámara solo gira en X (Pitch), nunca en Y: su eje horizontal de pantalla es siempre el eje X
	/// del mundo tal cual, y su eje vertical de pantalla es una mezcla de Z (el fondo de la sala) y de Y
	/// (la altura de pared), según el ángulo. Por trigonometría, un metro de fondo de sala ocupa
	/// sin(Pitch) metros de encuadre vertical, y un metro de alto de pared ocupa cos(Pitch): a 90°
	/// (mirando derecho hacia abajo) toda la altura de pared desaparece y el fondo se ve a tamaño real;
	/// a 0° (de lado) es al revés.
	/// </summary>
	private float SizeFor(Room room)
	{
		float pitch = Mathf.DegToRad(Pitch);

		// Vertical de pantalla: el fondo de la sala completo (norte + sur) más la altura de una pared.
		float verticalNeeded = room.HalfSize.Y * 2f * Mathf.Sin(pitch) + WallHeight * Mathf.Cos(pitch) + SouthWallExtra();

		// Horizontal de pantalla: el ancho de la sala más el margen de los pilares de las esquinas.
		float horizontalNeeded = (room.HalfSize.X + WallMargin) * 2f;

		Vector2 viewport = GetViewport().GetVisibleRect().Size;
		float aspect = viewport.Y > 0f ? viewport.X / viewport.Y : 16f / 9f;

		// Camera3D.Size es el alto del encuadre (keep_height); el ancho sale de dividir por el aspecto.
		// Se toma el que pida más tamaño, para que ninguno de los dos quede cortado.
		float sizeForHeight = verticalNeeded * FrameMargin;
		float sizeForWidth = horizontalNeeded * FrameMargin / aspect;
		return Mathf.Max(sizeForHeight, sizeForWidth);
	}

	/// <summary>Encuadre vertical extra (m de pantalla) que ocupa el muro sur rebajado: su grosor visto desde
	/// arriba más su altura vista de frente (misma trigonometría que SizeFor).</summary>
	private float SouthWallExtra()
	{
		float pitch = Mathf.DegToRad(Pitch);
		return WallThickness * Mathf.Sin(pitch) + SouthWallHeight * Mathf.Cos(pitch);
	}

	/// <summary>Rebaja el muro sur de la sala, esconde lo demás de la franja sur y deja normal todo lo otro.</summary>
	private void UpdateCutaway(Room room)
	{
		Vector3 center = room.GlobalPosition;
		float southEdge = center.Z + room.HalfSize.Y;   // en Godot el sur es +Z: el lado de la cámara

		foreach (Node node in GetTree().GetNodesInGroup(WallGroup))
		{
			if (node is not Node3D wall)
			{
				continue;
			}

			Vector3 p = wall.GlobalPosition;
			bool betweenCameraAndRoom = p.Z >= southEdge && p.Z <= southEdge + CutawayDepth
				&& Mathf.Abs(p.X - center.X) <= room.HalfSize.X + 1.0f;
			// El muro sur de esta sala está pegado a su borde (su centro, a medio grosor de muro).
			bool ownSouthWall = betweenCameraAndRoom && p.Z <= southEdge + WallThickness + 0.1f;
			// Los pilares de las esquinas (fuera del ancho interior) quedan enteros: así los muros de los
			// costados bajan completos hasta la esquina y no se ven cortados.
			bool corner = Mathf.Abs(p.X - center.X) > room.HalfSize.X;
			SetHidden(wall, betweenCameraAndRoom && !ownSouthWall);
			SetSquashed(wall, ownSouthWall && !corner ? SouthWallHeight / WallHeight : 1f);
		}
	}

	/// <summary>
	/// Aplasta en altura (factor 1 = normal) los modelos de un muro, pilar o puerta: sus hijos que no son
	/// colisión. Las piezas del kit tienen el origen en el piso, así que se aplastan hacia abajo.
	/// La escala original se guarda como metadato la primera vez, para poder devolverla.
	/// </summary>
	private static void SetSquashed(Node wall, float factor)
	{
		foreach (Node child in wall.GetChildren())
		{
			if (child is not Node3D model || child is CollisionShape3D || child is CollisionObject3D)
			{
				continue;
			}
			if (!model.HasMeta("escala_y_original"))
			{
				model.SetMeta("escala_y_original", model.Scale.Y);
			}
			float original = (float)model.GetMeta("escala_y_original");
			model.Scale = new Vector3(model.Scale.X, original * factor, model.Scale.Z);
		}
	}

	/// <summary>Pone "solo sombra" (o lo devuelve a normal) en el nodo y en todo lo que cuelga de él:
	/// un muro del kit trae sus mallas como hijos.</summary>
	private static void SetHidden(Node node, bool hidden)
	{
		if (node is GeometryInstance3D geometry)
		{
			geometry.CastShadow = hidden
				? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
				: GeometryInstance3D.ShadowCastingSetting.On;
		}

		foreach (Node child in node.GetChildren())
		{
			SetHidden(child, hidden);
		}
	}
}
