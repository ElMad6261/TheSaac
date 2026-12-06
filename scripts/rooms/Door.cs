using System.Collections.Generic;
using Godot;

/// <summary>
/// Puerta entre dos salas. Se abre sola, como en Isaac: cuando se despeja una de las dos salas que une.
/// - Escucha GameEvents.RoomCleared. Si la sala despejada es una de las suyas (Room.EstaJuntoA), abre.
/// - Isaac no la usa con E, y una vez abierta no se vuelve a cerrar: la única animación que corre es la de abrir.
/// - Mientras está cerrada no deja pasar: la colisión de la hoja ("Hoja") sigue a la animación.
///
/// Va en la raíz de puerta.tscn, puerta_jefe.tscn y puerta_tesoro.tscn. Necesita su hijo directo "AnimationPlayer".
/// Las animaciones salen de tools/godot/generar_animaciones_puerta.py ("Cerrar" y "Bloqueada" siguen en la
/// biblioteca por si hacen falta cuando haya enemigos, pero hoy nadie las reproduce).
/// </summary>
public partial class Door : Node3D
{
	/// <summary>Animación con la que abre: "Abrir", o "Desbloquear" en la puerta del tesoro
	/// (la llave gira, se esfuma y la hoja abre).</summary>
	[Export] public StringName AnimacionAbrir { get; set; } = "Abrir";

	/// <summary>
	/// Esta puerta lleva cerradura en los pisos generados (la del tesoro). Mientras está cerrada no abre al
	/// despejarse la sala: Isaac tiene que tocarla con una llave (GameState.Llaves), y la gasta.
	/// En los niveles hechos a mano (nivel_prueba) no aplica: ahí abre como cualquier otra.
	/// </summary>
	[Export] public bool CerraduraEnPisosGenerados { get; set; }

	/// <summary>Lo pone FloorLoader mientras hay un piso generado: activa las cerraduras.</summary>
	public static bool CerradurasActivas { get; set; }

	/// <summary>True si esta puerta, en este nivel, necesita llave para abrir.</summary>
	public bool ConLlave { get; private set; }

	/// <summary>
	/// Lo pone FloorLoader en los pisos generados: cada puerta lleva una luz de su color en el lado de la sala
	/// y un resplandor en el piso, para que se vea la salida aunque la puerta quede de canto (este/oeste) o escondida
	/// por la cámara (sur). En los niveles hechos a mano no se agrega nada.
	/// </summary>
	public static bool Resaltar { get; set; }

	/// <summary>Color de la luz y del resplandor: cálido en la normal, rojo en la del jefe, dorado en la del tesoro.</summary>
	[Export] public Color ColorSenal { get; set; } = new Color(1f, 0.68f, 0.4f);

	/// <summary>Puerta especial (jefe, tesoro): su luz late despacio para llamar la atención.</summary>
	[Export] public bool Especial { get; set; }

	// Puertas con cerradura que siguen cerradas: al abrir una con llave se abren las de su mismo paso
	// (en los pisos generados hay una puerta en cada punta del pasillo y no se cobran dos llaves).
	private static readonly List<Door> Cerradas = new List<Door>();

	private OmniLight3D _luz;
	private float _energiaLuz;
	private float _tiempo;

	/// <summary>La hoja terminó de abrir.</summary>
	[Signal] public delegate void PuertaAbiertaEventHandler();

	/// <summary>True desde que la puerta empieza a abrir (ya no vuelve a cerrarse).</summary>
	public bool Abierta { get; private set; }

	private AnimationPlayer _anim;

	public override void _Ready()
	{
		_anim = GetNode<AnimationPlayer>("AnimationPlayer");
		_anim.AnimationFinished += OnAnimacionTerminada;
		GameEvents.Instance.RoomCleared += OnRoomCleared;

		ConLlave = CerraduraEnPisosGenerados && CerradurasActivas;
		if (ConLlave)
		{
			Cerradas.Add(this);
			CrearCerradura();
		}

		if (Resaltar)
		{
			Callable.From(CrearSenal).CallDeferred();
		}
	}

	public override void _Process(double delta)
	{
		if (_luz == null || !Especial)
		{
			return;
		}
		// Latido lento de la luz de las puertas especiales (más marcado mientras el tesoro sigue cerrado).
		_tiempo += (float)delta;
		float amplitud = ConLlave && !Abierta ? 0.45f : 0.2f;
		_luz.LightEnergy = _energiaLuz * (1f + amplitud * Mathf.Sin(_tiempo * 3f));
	}

	// Luz y resplandor del lado de la sala (+Z local; el -Z apunta hacia afuera, al pasillo). Cuelgan del marcador
	// del vano y no de la puerta, porque la cámara esconde la puerta del muro sur y estos tienen que seguir viéndose.
	private void CrearSenal()
	{
		Node3D marcador = GetParentOrNull<Node3D>();
		if (marcador == null)
		{
			return;
		}

		// Luces tenues: es un sótano. (Antes 1.5 / 1.2 de energía y 3.2 / 2.6 m de alcance.)
		_energiaLuz = Especial ? 0.9f : 0.6f;
		_luz = new OmniLight3D
		{
			Name = "LuzPuerta",
			Position = new Vector3(0, 1.1f, 0.7f),
			LightColor = ColorSenal,
			LightEnergy = _energiaLuz,
			OmniRange = Especial ? 2.2f : 1.8f,
			OmniAttenuation = 1.4f,
			ShadowEnabled = false,
		};
		marcador.AddChild(_luz);

		// Resplandor en el piso: la luz de la puerta "derramada" hacia la sala, fuerte junto al vano y
		// desvaneciéndose hacia adentro. Marca la salida desde cualquier lado (también las de los costados,
		// que se ven de canto, y la del sur, que la cámara esconde) sin parecer un objeto suelto en el piso.
		marcador.AddChild(new MeshInstance3D
		{
			Name = "Resplandor",
			Mesh = CrearResplandor(Especial ? 0.3f : 0.18f),
			Position = new Vector3(0, 0.01f, 0),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	// Trapecio en el piso, del ancho del vano junto al muro (cara de adentro, z = 0.25) y más ancho hacia la
	// sala. La transparencia va por color de vértice: un StandardMaterial3D con textura de canal alfa no se
	// dibujaba bien en este proyecto (ver CLAUDE.md), el color por vértice sí.
	private ArrayMesh CrearResplandor(float alfaJuntoAlMuro)
	{
		const float cerca = 0.25f, lejos = 1.0f;      // de la cara de adentro del muro hasta 0.75 m dentro de la sala
		const float anchoCerca = 0.75f, anchoLejos = 0.95f;   // mitades del ancho
		Color fuerte = new Color(ColorSenal, alfaJuntoAlMuro);
		Color nada = new Color(ColorSenal, 0f);

		SurfaceTool st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		void Vertice(float x, float z, Color color)
		{
			st.SetNormal(Vector3.Up);   // SurfaceTool pide color y normal antes de cada vértice
			st.SetColor(color);
			st.AddVertex(new Vector3(x, 0, z));
		}
		// Dos triángulos: (cerca izq, lejos izq, lejos der) y (cerca izq, lejos der, cerca der).
		Vertice(-anchoCerca, cerca, fuerte);
		Vertice(-anchoLejos, lejos, nada);
		Vertice(anchoLejos, lejos, nada);
		Vertice(-anchoCerca, cerca, fuerte);
		Vertice(anchoLejos, lejos, nada);
		Vertice(anchoCerca, cerca, fuerte);

		ArrayMesh malla = st.Commit();
		malla.SurfaceSetMaterial(0, new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,   // se ve sin importar el orden de los vértices
		});
		return malla;
	}

	// Zona alrededor de la puerta (de los dos lados) donde Isaac la toca para abrirla con una llave.
	private void CrearCerradura()
	{
		Area3D zona = new Area3D
		{
			Name = "Cerradura",
			CollisionLayer = 0,
			CollisionMask = 2,   // Jugador
			Monitorable = false,
		};
		zona.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(1.6f, 2.0f, 1.8f) },
			Position = new Vector3(0, 1.0f, 0),
		});
		zona.BodyEntered += cuerpo =>
		{
			if (!Abierta && cuerpo.IsInGroup("jugador") && GameState.Instance.GastarLlave())
			{
				Desbloquear();
			}
		};
		AddChild(zona);
	}

	// Abre con la llave: esta puerta y la de la otra punta del pasillo, con un efecto que se ve desde
	// cualquier lado (la llave de la hoja no se ve si la puerta queda de canto o en el muro sur).
	private void Desbloquear()
	{
		foreach (Door otra in Cerradas.ToArray())
		{
			if (otra != this && IsInstanceValid(otra) && otra.GlobalPosition.DistanceTo(GlobalPosition) < 6f)
			{
				otra.Abrir();
			}
		}
		Abrir();
		EfectoLlave();
	}

	// Una llave grande aparece sobre el vano, por encima de los muros, gira dos vueltas con un destello
	// dorado, sube y se esfuma. Va en el padre de la sala para que la cámara no la esconda con el muro sur.
	private void EfectoLlave()
	{
		Mesh malla = KeyPickup.MallaLlave();
		Node3D raiz = GetTree().CurrentScene as Node3D;
		if (malla == null || raiz == null)
		{
			return;
		}

		Node3D efecto = new Node3D { Name = "EfectoLlave" };
		raiz.AddChild(efecto);
		// Sobre la cabeza de Isaac (que es quien usó la llave), de frente a la cámara y siempre dentro de la
		// pantalla: si la puerta está arriba del todo, la llave se baja lo que haga falta para no cortarse.
		Node3D isaac = GetTree().GetFirstNodeInGroup("jugador") as Node3D;
		Vector3 punto = (isaac?.GlobalPosition ?? GlobalPosition) + Vector3.Up * 2.7f;
		Camera3D camara = GetViewport().GetCamera3D();
		if (camara != null)
		{
			efecto.GlobalBasis = camara.GlobalBasis;
			float pxPorMetro = GetViewport().GetVisibleRect().Size.Y / Mathf.Max(camara.Size, 0.01f);
			float margenArriba = 0.09f * GetViewport().GetVisibleRect().Size.Y;
			float falta = margenArriba - camara.UnprojectPosition(punto).Y;
			if (falta > 0)
			{
				punto -= camara.GlobalBasis.Y * (falta / pxPorMetro);
			}
		}
		efecto.GlobalPosition = punto;
		Node3D giro = new Node3D { Name = "Giro", Scale = Vector3.One * 0.1f };
		efecto.AddChild(giro);

		MeshInstance3D llave = new MeshInstance3D
		{
			Mesh = malla,
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.82f, 0.3f),
				EmissionEnabled = true,
				Emission = new Color(1f, 0.75f, 0.2f),
				EmissionEnergyMultiplier = 0.25f,
				Metallic = 0.6f,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		llave.Position = -malla.GetAabb().GetCenter();
		giro.AddChild(llave);

		OmniLight3D destello = new OmniLight3D
		{
			LightColor = new Color(1f, 0.8f, 0.3f),
			LightEnergy = 0f,
			OmniRange = 4.5f,
		};
		efecto.AddChild(destello);

		Tween t = efecto.CreateTween();
		t.TweenProperty(giro, "scale", Vector3.One * 3f, 0.25f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		t.Parallel().TweenProperty(destello, "light_energy", 2f, 0.25f);
		t.TweenProperty(giro, "rotation_degrees:y", 720f, 0.9f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
		t.TweenProperty(efecto, "global_position:y", efecto.GlobalPosition.Y + 1.0f, 0.35f);
		t.Parallel().TweenProperty(giro, "scale", Vector3.Zero, 0.35f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
		t.Parallel().TweenProperty(destello, "light_energy", 0f, 0.35f);
		t.TweenCallback(Callable.From(efecto.QueueFree));
	}

	public override void _ExitTree()
	{
		Cerradas.Remove(this);
		// GameEvents vive toda la partida y la puerta no: al salir del árbol hay que soltarse de la señal.
		if (IsInstanceValid(GameEvents.Instance))
		{
			GameEvents.Instance.RoomCleared -= OnRoomCleared;
		}
	}

	private void OnRoomCleared(Room sala)
	{
		// Cada puerta está en la pared que comparten dos salas: abre si se despejó cualquiera de las dos.
		if (!ConLlave && sala.EstaJuntoA(GlobalPosition))
		{
			Abrir();
		}
	}

	/// <summary>Abre la puerta (una sola vez). También lo puede llamar otro objeto, por ejemplo un interruptor.</summary>
	public void Abrir()
	{
		if (Abierta)
		{
			return;
		}

		Abierta = true;
		Cerradas.Remove(this);
		_anim.Play(AnimacionAbrir);
	}

	private void OnAnimacionTerminada(StringName nombre)
	{
		if (nombre == AnimacionAbrir)
		{
			EmitSignal(SignalName.PuertaAbierta);
		}
	}
}
