using Godot;

/// <summary>
/// La cara de Isaac. Va en scenes/player/jugador.tscn → Cara.
///
/// La cara NO es geometría: es un dibujo. Este nodo es un cuadrado (QuadMesh) que se coloca cada
/// cuadro sobre la cabeza, siempre de frente a la cámara, y muestra UNA celda de la textura
/// assets/texturas/T_Cara_Isaac.png. Esa textura es un atlas: las columnas son hacia dónde mira la
/// cabeza y las filas la expresión.
///
///              frente    espaldas   izquierda   derecha
///   normal      (0,0)     (vacía)      (0,2)      (0,3)
///   herido      (1,0)     (vacía)      (1,2)      (1,3)
///
/// Para cambiar cómo se ve la cara se edita el PNG en cualquier editor de pixel art (Aseprite) y se
/// reimporta en Godot. No hace falta tocar Blender ni este script. Para agregar una expresión nueva
/// basta una fila más en el atlas, un valor más en el enum y subir Filas.
///
/// Mirando hacia el fondo (espaldas) la celda está vacía a propósito: se ve la nuca.
///
/// Esto reemplaza al juego de mallas Cara_* que traía isaac.blend (ojo, boca y lágrima, una pieza por
/// dirección y por expresión, proyectadas a mano sobre la cabeza). Aquellas piezas siguen en el .blend
/// y este script solo las ESCONDE, así que volver atrás es borrar este nodo.
/// </summary>
public partial class CaraIsaac : MeshInstance3D
{
	public enum Expresion
	{
		Normal,
		Herido,
	}

	/// <summary>Hacia dónde mira la cabeza, en coordenadas de pantalla.</summary>
	public enum Direccion
	{
		Frente,
		Espaldas,
		Izquierda,
		Derecha,
	}

	/// <summary>El atlas con todas las caras.</summary>
	[Export] public Texture2D Atlas { get; set; }

	/// <summary>Cuántas celdas tiene el atlas. Las columnas son direcciones y las filas expresiones.</summary>
	[Export] public int Columnas { get; set; } = 4;
	[Export] public int Filas { get; set; } = 2;

	/// <summary>
	/// Lado del cuadro en metros, con la cabeza a tamaño 1. Cada celda del atlas cubre 1.25 radios de
	/// cabeza desde el centro, así que el lado son 2.36 radios. Medido en el juego comparando la cara
	/// nueva contra las piezas 3D viejas: 1.20 (sale más que el radio de la malla porque la silueta
	/// de la cabeza incluye el contorno negro del modificador Solidify). El valor sale de medir, no de calcular.
	/// El tamaño real se multiplica por la escala del hueso Head (PlayerController.HeadScale), así que
	/// la cara acompaña sola si se cambia el tamaño de la cabeza.
	/// </summary>
	[Export] public float Lado { get; set; } = 1.058f;

	/// <summary>
	/// Cuánto se sube la cara en la vertical de la PANTALLA, en metros. El centro del cuadro no cae
	/// exactamente sobre el centro de la silueta de la cabeza; 0.029 lo cuadra (son 0.06 radios).
	/// </summary>
	[Export] public float AjusteVertical { get; set; } = 0.029f;

	/// <summary>Centro de la cabeza en el espacio del modelo (ejes de Godot).</summary>
	[Export] public Vector3 CentroCabeza { get; set; } = new Vector3(0.0f, 1.0035f, 0.0f);

	/// <summary>Cuánto se adelanta el cuadro hacia la cámara, para que quede delante de la cabeza.</summary>
	[Export] public float Adelanto { get; set; } = 0.45f;

	/// <summary>Nodo del modelo de Isaac, de donde salen el esqueleto y las piezas viejas.</summary>
	[Export] public NodePath RutaModelo { get; set; } = "../Modelo";

	public Expresion Actual { get; private set; }
	public Direccion Mirando { get; private set; }

	private Skeleton3D _skeleton;
	private int _headBone = -1;
	private StandardMaterial3D _material;

	public override void _Ready()
	{
		Node modelo = GetNode(RutaModelo);
		_skeleton = modelo.FindChild("Skeleton3D", true, false) as Skeleton3D;
		if (_skeleton != null)
		{
			_headBone = _skeleton.FindBone("Head");
		}
		if (_headBone < 0)
		{
			GD.PushWarning("CaraIsaac: no está el hueso Head; la cara no va a seguir a la cabeza.");
		}

		EsconderPiezasViejas(modelo);

		Mesh = new QuadMesh { Size = new Vector2(Lado, Lado) };

		// Sin iluminar y con filtro "vecino más cercano" para que el pixel art salga nítido.
		// AlphaScissor en vez de transparencia normal: bordes duros y sin problemas de orden de dibujo.
		// Billboard: el cuadro siempre mira a la cámara, así la cara nunca se deforma ni se ve de canto.
		_material = new StandardMaterial3D
		{
			AlbedoTexture = Atlas,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
			Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
			AlphaScissorThreshold = 0.5f,
			BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			BillboardKeepScale = true,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			Uv1Scale = new Vector3(1.0f / Columnas, 1.0f / Filas, 1.0f),
		};
		MaterialOverride = _material;

		Aplicar();
	}

	/// <summary>Cambia la expresión. La llama PlayerController con la pose de daño.</summary>
	public void Mostrar(Expresion expresion)
	{
		if (Actual == expresion)
		{
			return;
		}
		Actual = expresion;
		Aplicar();
	}

	/// <summary>Cambia hacia dónde mira la cara. La llama PlayerController con la dirección de la cabeza.</summary>
	public void MirarHacia(Direccion direccion)
	{
		if (Mirando == direccion)
		{
			return;
		}
		Mirando = direccion;
		Aplicar();
	}

	// Elige la celda del atlas: la columna es la dirección y la fila la expresión.
	private void Aplicar()
	{
		if (_material == null)
		{
			return;
		}
		_material.Uv1Offset = new Vector3((int)Mirando / (float)Columnas, (int)Actual / (float)Filas, 0.0f);
	}

	// La cara se coloca sobre la cabeza y se adelanta hacia la cámara para quedar delante de ella.
	// Va en _Process (es solo visual) y después de que el esqueleto ya se actualizó.
	public override void _Process(double delta)
	{
		if (_headBone < 0)
		{
			return;
		}

		// Del espacio en reposo del modelo al mundo, pasando por la pose actual del hueso Head.
		Transform3D aMundo = _skeleton.GlobalTransform
			* _skeleton.GetBoneGlobalPose(_headBone)
			* _skeleton.GetBoneGlobalRest(_headBone).AffineInverse();

		Vector3 centro = aMundo * CentroCabeza;
		Camera3D camara = GetViewport().GetCamera3D();
		if (camara != null)
		{
			// El eje Z de la cámara apunta hacia ella, así que esto acerca el cuadro al espectador;
			// el eje Y es la vertical de la pantalla, que es por donde se ajusta la altura de la cara.
			centro += camara.GlobalBasis.Z * Adelanto;
			centro += camara.GlobalBasis.Y * (AjusteVertical * _skeleton.GetBonePoseScale(_headBone).X);
		}
		GlobalPosition = centro;

		// La cabeza se encoge con PlayerController.HeadScale (escala del hueso): la cara la acompaña.
		float escala = _skeleton.GetBonePoseScale(_headBone).X;
		Scale = Vector3.One * escala;
	}

	// Las mallas de la cara que trae isaac.blend ya no se usan: se esconden, no se borran.
	private static void EsconderPiezasViejas(Node modelo)
	{
		foreach (Node nodo in modelo.FindChildren("Cara_*", "MeshInstance3D", true, false))
		{
			((MeshInstance3D)nodo).Visible = false;
		}
	}
}
