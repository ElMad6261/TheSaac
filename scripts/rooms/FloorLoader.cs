using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Arma los pisos generados: va en la raíz de scenes/rooms/nivel_aleatorio.tscn.
///
/// Semillas (ver Semilla.cs): la partida tiene una semilla, que se muestra como código ("K3TR 9BWX") en el
/// HUD. De ella salen la del mapa de cada piso, la de cada sala y la de cada cofre. Misma semilla = mismo
/// recorrido completo: mapa, salas, llaves y lo que sale de los cofres.
///
/// Por cada piso:
/// 1. FloorGenerator arma el mapa (qué sala va en cada celda). El número de salas crece con el piso, con
///    la fórmula del original: 5 + piso·10/3 + (0 o 1), hasta 20.
/// 2. Se instancia una escena por celda (FloorConfig.PickRoom) con sus puertas. Las puertas que llevan al
///    jefe o al tesoro usan la escena de esa sala aunque estén en la pared de la vecina.
/// 3. Cada sala normal se llena con una distribución del XML de Isaac (RoomCatalog + RoomPopulator).
///    Si el tesoro va con llave, se asegura que haya al menos una llave en el piso.
/// 4. FloorShell rellena con piedra todo lo que no es sala, con pasillos entre salas conectadas.
/// 5. En la sala del jefe va la trampilla; al pisarla (abierta) se baja al siguiente piso con un fundido.
///    En el último piso de la lista (Basement 2) no hay trampilla: va el cofre final, y al abrirlo sale la
///    pantalla de fin (PantallaFin.cs).
/// </summary>
public partial class FloorLoader : Node3D
{
	/// <summary>Pisos de la partida, en orden: [basement_1.tres, basement_2.tres]. El último termina el juego.</summary>
	[Export] public Godot.Collections.Array<FloorConfig> Pisos { get; set; } = new Godot.Collections.Array<FloorConfig>();

	/// <summary>Datos del piso actual (GameState.Piso 1 → Pisos[0]). Null si la lista está vacía.</summary>
	public FloorConfig Floor => Pisos.Count == 0 ? null : Pisos[Mathf.Clamp(GameState.Instance.Piso - 1, 0, Pisos.Count - 1)];

	/// <summary>True en el último piso de la lista: ahí no hay trampilla sino cofre final.</summary>
	public bool EsUltimoPiso => GameState.Instance.Piso >= Pisos.Count;

	/// <summary>Código de semilla para jugar una partida concreta ("K3TR 9BWX"). Vacío = la del GameState o una al azar.</summary>
	[Export] public string CodigoSemilla { get; set; } = "";

	/// <summary>Semilla numérica (la de antes). Si no es 0 y no hay código, manda esta.</summary>
	[Export] public int Seed { get; set; }

	/// <summary>Puerta que se pone en la pared de una sala vecina del jefe.</summary>
	[Export] public PackedScene PuertaJefe { get; set; }

	/// <summary>Puerta que se pone en la pared de una sala vecina del tesoro.</summary>
	[Export] public PackedScene PuertaTesoro { get; set; }

	/// <summary>Trampilla al siguiente piso (scenes/props/trampilla.tscn).</summary>
	[Export] public PackedScene Trampilla { get; set; }

	/// <summary>Cofre del final, en la sala del jefe del último piso (scenes/props/cofre.tscn con Final = true).</summary>
	[Export] public PackedScene CofreFinal { get; set; }

	/// <summary>Segundos que tarda la pantalla en irse a negro mientras Isaac cae por la trampilla.</summary>
	[Export] public float SegundosFundido { get; set; } = 0.6f;

	/// <summary>Segundos que la pantalla se queda en negro entre un piso y otro.</summary>
	[Export] public float SegundosEnNegro { get; set; } = 0.5f;

	/// <summary>Segundos que tarda en aclararse la pantalla en el piso nuevo.</summary>
	[Export] public float SegundosAclarar { get; set; } = 0.8f;

	/// <summary>Se avisa cuando un piso queda armado (el minimapa lo escucha).</summary>
	public static event Action<FloorLoader> PisoArmado;

	/// <summary>Se avisa cuando Isaac entra a una sala que no había visitado (para el minimapa).</summary>
	public static event Action<FloorLoader> MapaCambio;

	/// <summary>Mapa del piso actual.</summary>
	public FloorLayout Mapa { get; private set; }

	/// <summary>Celda en la que está Isaac.</summary>
	public Vector2I CeldaActual { get; private set; }

	/// <summary>Celdas que Isaac ya visitó.</summary>
	public HashSet<Vector2I> Visitadas { get; } = new HashSet<Vector2I>();

	/// <summary>Nombre del piso actual para mostrar ("BASEMENT 2").</summary>
	public string NombrePiso { get; private set; } = "";

	private readonly Dictionary<Room, Vector2I> _celdas = new Dictionary<Room, Vector2I>();

	// Dónde aparece Isaac respecto al centro de la sala inicial (un poco al sur, mirando a la sala).
	private static readonly Vector3 PlayerSpawnOffset = new Vector3(0, 0.05f, 1);

	// Mitad de una sala del kit hasta la cara de afuera de sus muros (los muros miden 0.5 m: 5.5 + 0.25, 3.5 + 0.25).
	private static readonly Vector2 MedioExterior = new Vector2(5.75f, 3.75f);

	private const string Catalogo = "res://data/rooms/salas_sotano.json";

	private bool _bajando;
	private bool _cruzando;

	/// <summary>Segundos que tarda Isaac en cruzar el pasillo de una sala a otra (lo lleva solo, como en Isaac).</summary>
	[Export] public float SegundosCruce { get; set; } = 0.22f;

	/// <summary>Segundos que tarda la cámara en deslizarse a la sala nueva.</summary>
	[Export] public float SegundosCamara { get; set; } = 0.25f;

	public override void _Ready()
	{
		PuertaJefe ??= GD.Load<PackedScene>("res://scenes/props/puerta/puerta_jefe.tscn");
		PuertaTesoro ??= GD.Load<PackedScene>("res://scenes/props/puerta/puerta_tesoro.tscn");
		Trampilla ??= GD.Load<PackedScene>("res://scenes/props/trampilla.tscn");
		CofreFinal ??= GD.Load<PackedScene>("res://scenes/props/cofre.tscn");

		Door.Resaltar = true;
		GameEvents.Instance.RoomEntered += OnRoomEntered;

		// Qué semilla manda: el código del Inspector, la numérica, la de la partida en curso o una nueva.
		uint semilla;
		if (Semilla.DesdeCodigo(CodigoSemilla, out uint delCodigo))
		{
			semilla = delCodigo;
		}
		else if (Seed != 0)
		{
			semilla = (uint)Seed;
		}
		else if (GameState.Instance.SemillaPartida != 0)
		{
			semilla = GameState.Instance.SemillaPartida;
		}
		else
		{
			semilla = Semilla.Nueva();
		}

		if (semilla != GameState.Instance.SemillaPartida)
		{
			GameState.Instance.EmpezarPartida(semilla);
		}

		Build();
	}

	public override void _ExitTree()
	{
		Door.CerradurasActivas = false;
		Door.Resaltar = false;
		if (IsInstanceValid(GameEvents.Instance))
		{
			GameEvents.Instance.RoomEntered -= OnRoomEntered;
		}
	}

	/// <summary>Arma el piso GameState.Piso de la partida GameState.SemillaPartida. Si ya había uno, lo reemplaza.</summary>
	public void Build()
	{
		if (Floor == null)
		{
			GD.PushError("FloorLoader: la lista Pisos está vacía (data/floors/basement_1.tres, basement_2.tres).");
			return;
		}
		// Las cerraduras del tesoro dependen del piso: se fijan antes de crear las puertas.
		Door.CerradurasActivas = Floor.TesoroConLlave;

		uint partida = GameState.Instance.SemillaPartida;
		int piso = GameState.Instance.Piso;
		uint semillaPiso = Semilla.Derivar(partida, piso, "piso");

		int cantidad = Floor.CantidadSalas(piso, new Rng(Semilla.Derivar(semillaPiso, 0, "cantidad")));
		FloorLayout layout = FloorGenerator.Generate(Floor, (int)semillaPiso, cantidad);
		if (layout == null)
		{
			return;
		}
		Mapa = layout;
		GameState.Instance.StartFloor(Floor, (int)semillaPiso);
		NombrePiso = Floor.FloorName.ToUpperInvariant();

		// Se quita el piso anterior (RemoveChild primero para que desaparezca en este mismo cuadro).
		Node3D rooms = GetNode<Node3D>("Salas");
		Vaciar(rooms);
		Node3D macizo = GetNodeOrNull<Node3D>("Macizo");
		if (macizo == null)
		{
			macizo = new Node3D { Name = "Macizo" };
			AddChild(macizo);
		}
		Vaciar(macizo);
		_celdas.Clear();
		Visitadas.Clear();

		RoomCatalog catalogo = RoomCatalog.Cargar(Catalogo);
		Rng rngEscenas = new Rng(Semilla.Derivar(semillaPiso, 0, "escenas"));
		float margen = Mathf.Max(Floor.CellSize.X - 2 * MedioExterior.X, Floor.CellSize.Y - 2 * MedioExterior.Y) + 1.6f;

		int llaves = 0;
		List<(Room Sala, RoomCatalog.Variante Variante)> normales = new List<(Room, RoomCatalog.Variante)>();
		Room salaJefe = null;

		// Recorrido en orden fijo (por fila y columna): el diccionario no garantiza orden, y la semilla sí lo necesita.
		List<Vector2I> celdas = new List<Vector2I>(layout.Cells.Keys);
		celdas.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));

		foreach (Vector2I celda in celdas)
		{
			RoomType tipo = layout.Cells[celda];
			RoomData data = Floor.PickRoom(tipo, rngEscenas);
			if (data == null || data.Scene == null)
			{
				GD.PushError($"FloorLoader: el piso no tiene ninguna sala de tipo {tipo}.");
				continue;
			}

			Room room = data.Scene.Instantiate<Room>();
			room.Name = $"Sala_{celda.X}_{celda.Y}_{tipo}";
			room.Position = layout.ToWorld(celda, Floor.CellSize);
			room.DoorNorth = layout.HasNeighbor(celda, FloorLayout.North);
			room.DoorSouth = layout.HasNeighbor(celda, FloorLayout.South);
			room.DoorEast = layout.HasNeighbor(celda, FloorLayout.East);
			room.DoorWest = layout.HasNeighbor(celda, FloorLayout.West);
			room.MargenPuertas = margen;

			// La puerta de un paso está en la pared norte u oeste de una de las dos salas. Si del otro lado
			// está el jefe o el tesoro, la puerta tiene que ser la suya aunque la pared sea de esta sala.
			room.PuertasEnTodosLosVanos = true;
			room.DoorSceneNorth = PuertaEspecial(layout, celda + FloorLayout.North) ?? room.DoorSceneNorth;
			room.DoorSceneWest = PuertaEspecial(layout, celda + FloorLayout.West) ?? room.DoorSceneWest;
			room.DoorSceneSouth = PuertaEspecial(layout, celda + FloorLayout.South) ?? room.DoorSceneSouth;
			room.DoorSceneEast = PuertaEspecial(layout, celda + FloorLayout.East) ?? room.DoorSceneEast;

			if (tipo == RoomType.Boss && room.GetNodeOrNull("PuntoPremio") == null)
			{
				// El centro es de la trampilla: el premio del jefe cae un poco más al sur.
				room.AddChild(new Node3D { Name = "PuntoPremio", Position = new Vector3(0, 0, 1.6f) });
			}

			rooms.AddChild(room);
			_celdas[room] = celda;

			if (tipo == RoomType.Normal)
			{
				Rng rngSala = new Rng(Semilla.Derivar(semillaPiso, celda.X * 64 + celda.Y, "sala"));
				RoomCatalog.Variante variante = catalogo.Elegir(room.DoorNorth, room.DoorSouth, room.DoorEast, room.DoorWest,
					Floor.Dificultad, rngSala);
				if (variante != null)
				{
					llaves += RoomPopulator.Llenar(room, variante, rngSala);
				}
				normales.Add((room, variante));
			}
			else if (tipo == RoomType.Boss)
			{
				salaJefe = room;
			}
		}

		// Sin llave en el piso, la sala del tesoro quedaría cerrada para siempre: se pone una en una sala normal.
		if (Floor.TesoroConLlave && llaves == 0 && normales.Count > 0)
		{
			Rng rngLlave = new Rng(Semilla.Derivar(semillaPiso, 0, "llave"));
			for (int intento = 0; intento < normales.Count; intento++)
			{
				var (sala, variante) = normales[rngLlave.Next(normales.Count)];
				if (RoomPopulator.PonerLlave(sala, variante, rngLlave))
				{
					break;
				}
			}
		}

		// En el centro de la sala del jefe: la trampilla al piso siguiente o, en el último piso, el cofre final.
		if (salaJefe != null)
		{
			Vector3 centro = salaJefe.GetNodeOrNull<Node3D>("PuntoTrampilla")?.Position ?? Vector3.Zero;
			if (!EsUltimoPiso && Trampilla != null)
			{
				Node3D trampilla = Trampilla.Instantiate<Node3D>();
				trampilla.Position = centro;
				salaJefe.AddChild(trampilla);
			}
			else if (EsUltimoPiso && CofreFinal != null)
			{
				Chest cofre = CofreFinal.Instantiate<Chest>();
				cofre.Final = true;
				cofre.Position = centro;
				cofre.Scale = Vector3.One * 1.5f;   // más grande que los cofres normales, para que se note
				cofre.Abierto += FinDePartida;
				salaJefe.AddChild(cofre);
			}
		}

		FloorShell.Construir(macizo, layout, Floor.CellSize, MedioExterior);
		CrearCruces(macizo, layout);

		CharacterBody3D player = GetNode<CharacterBody3D>("Jugador");
		player.Position = layout.ToWorld(layout.Start, Floor.CellSize) + PlayerSpawnOffset;
		player.Velocity = Vector3.Zero;
		CeldaActual = layout.Start;
		Visitadas.Add(layout.Start);

		RoomCamera camara = GetNodeOrNull<RoomCamera>("Camara");
		if (camara != null)
		{
			camara.TransitionTime = SegundosCamara;
			camara.Reiniciar();
		}

		string codigo = Semilla.ACodigo(partida);
		GD.Print($"{NombrePiso} · semilla {codigo} ({cantidad} salas):\n{layout.ToAscii()}");
		GameEvents.Instance.EmitSignal(GameEvents.SignalName.PisoEmpezado, NombrePiso, codigo);
		PisoArmado?.Invoke(this);
	}

	// Como en Isaac, cruzar una puerta es casi instantáneo: en cuanto Isaac pisa el pasillo, se lo lleva solo
	// hasta la entrada de la otra sala mientras la cámara se desliza. Así el pasillo (que está ahí para que el
	// macizo llene la pantalla) no se camina. Un área por cada par de salas conectadas.
	private void CrearCruces(Node3D padre, FloorLayout layout)
	{
		Dictionary<Vector2I, Room> salas = new Dictionary<Vector2I, Room>();
		foreach (KeyValuePair<Room, Vector2I> par in _celdas)
		{
			salas[par.Value] = par.Key;
		}

		foreach (KeyValuePair<Vector2I, Room> par in salas)
		{
			foreach (Vector2I dir in new[] { FloorLayout.East, FloorLayout.South })
			{
				if (!salas.TryGetValue(par.Key + dir, out Room otra))
				{
					continue;
				}
				Room una = par.Value;
				bool horizontal = dir == FloorLayout.East;

				// El pasillo va de la cara de afuera del muro de una sala a la de la otra.
				Vector3 a = una.GlobalPosition, b = otra.GlobalPosition;
				float hueco = horizontal ? (b.X - a.X) - 2 * MedioExterior.X : (b.Z - a.Z) - 2 * MedioExterior.Y;
				Vector3 tamano = horizontal
					? new Vector3(hueco - 0.2f, 2f, FloorShell.AnchoPasillo - 0.1f)
					: new Vector3(FloorShell.AnchoPasillo - 0.1f, 2f, hueco - 0.2f);

				Area3D cruce = new Area3D
				{
					Name = "Cruce",
					CollisionLayer = 0,
					CollisionMask = 2,   // Jugador
					Monitorable = false,
					Position = (a + b) / 2 + Vector3.Up * 1f,
				};
				cruce.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamano } });
				// Diferido: la señal llega en plena física y ahí no se debe cambiar el modo de proceso de Isaac.
				cruce.BodyEntered += cuerpo => Callable.From(() => Cruzar(cuerpo, una, otra)).CallDeferred();
				padre.AddChild(cruce);
			}
		}
	}

	private void Cruzar(Node3D cuerpo, Room una, Room otra)
	{
		if (_cruzando || _bajando || cuerpo is not CharacterBody3D isaac || !isaac.IsInGroup("jugador"))
		{
			return;
		}

		// Va hacia la sala que tiene más lejos (de la que viene está pegada a su espalda).
		Room destino = isaac.GlobalPosition.DistanceSquaredTo(una.GlobalPosition) > isaac.GlobalPosition.DistanceSquaredTo(otra.GlobalPosition) ? una : otra;
		Room origen = destino == una ? otra : una;
		Vector3 eje = destino.GlobalPosition - origen.GlobalPosition;
		eje.Y = 0;
		eje = eje.Normalized();

		// Llega justo pasando la puerta de la sala nueva, en el centro del vano.
		float medio = Mathf.Abs(eje.X) > 0.5f ? destino.HalfSize.X : destino.HalfSize.Y;
		Vector3 llegada = destino.GlobalPosition - eje * (medio - 0.75f);
		llegada.Y = isaac.GlobalPosition.Y;

		_cruzando = true;
		isaac.ProcessMode = ProcessModeEnum.Disabled;
		Vector3 velocidad = isaac.Velocity;

		// La cámara (y el minimapa) se van a la sala nueva desde ya, a la par que Isaac.
		GameEvents.Instance.EmitSignal(GameEvents.SignalName.RoomEntered, destino);

		Tween tween = CreateTween();
		tween.TweenProperty(isaac, "global_position", llegada, SegundosCruce);
		tween.TweenCallback(Callable.From(() =>
		{
			isaac.ProcessMode = ProcessModeEnum.Inherit;
			isaac.Velocity = velocidad;   // sigue caminando como venía, sin frenazo
			_cruzando = false;
		}));
	}

	private PackedScene PuertaEspecial(FloorLayout layout, Vector2I vecina)
	{
		if (!layout.Cells.TryGetValue(vecina, out RoomType tipo))
		{
			return null;
		}
		return tipo switch
		{
			RoomType.Boss => PuertaJefe,
			RoomType.Treasure => PuertaTesoro,
			_ => null,
		};
	}

	private static void Vaciar(Node nodo)
	{
		foreach (Node viejo in nodo.GetChildren())
		{
			nodo.RemoveChild(viejo);
			viejo.QueueFree();
		}
	}

	private void OnRoomEntered(Room room)
	{
		if (!_celdas.TryGetValue(room, out Vector2I celda))
		{
			return;
		}
		CeldaActual = celda;
		Visitadas.Add(celda);
		MapaCambio?.Invoke(this);
	}

	/// <summary>Lo llama la trampilla: Isaac cae por el hueco, fundido a negro, se arma el siguiente piso y
	/// la pantalla se vuelve a aclarar mientras aparece el cartel "BASEMENT 2".</summary>
	public async void BajarDePiso(Node3D trampilla)
	{
		if (_bajando)
		{
			return;
		}
		_bajando = true;

		CharacterBody3D player = GetNode<CharacterBody3D>("Jugador");
		player.ProcessMode = ProcessModeEnum.Disabled;
		player.Velocity = Vector3.Zero;

		// Isaac se mete al hueco (va al centro de la trampilla y se hunde) y a la vez la pantalla se va a negro.
		Vector3 hueco = trampilla.GlobalPosition;
		Tween caida = CreateTween();
		caida.TweenProperty(player, "global_position", new Vector3(hueco.X, player.GlobalPosition.Y, hueco.Z), 0.15f);
		caida.TweenProperty(player, "global_position:y", hueco.Y - 1.2f, SegundosFundido);
		Fundido.Instance.Oscurecer(SegundosFundido);   // termina un poco antes que la caída (0.15 s más corta)

		// Se espera a la CAÍDA, no al fundido: si el piso nuevo se arma antes de que termine este tween, su
		// último paso vuelve a poner a Isaac en la altura del hueco (bajo el piso) y desaparece.
		await ToSignal(caida, Tween.SignalName.Finished);

		// Con la pantalla en negro se arma el piso nuevo (Build saca el cartel con el nombre del piso).
		GameState.Instance.SiguientePiso();
		Build();
		await ToSignal(GetTree().CreateTimer(SegundosEnNegro), SceneTreeTimer.SignalName.Timeout);

		// Isaac vuelve a moverse recién cuando la pantalla empieza a aclararse.
		player.ProcessMode = ProcessModeEnum.Inherit;
		Fundido.Instance.Aclarar(SegundosAclarar);
		_bajando = false;
	}

	// Lo avisa el cofre final al abrirse: un momento para ver cómo se abre y sale la pantalla de fin.
	private async void FinDePartida()
	{
		await ToSignal(GetTree().CreateTimer(0.8f), SceneTreeTimer.SignalName.Timeout);
		GetNode<CharacterBody3D>("Jugador").ProcessMode = ProcessModeEnum.Disabled;

		await ToSignal(Fundido.Instance.Oscurecer(0.8f), Tween.SignalName.Finished);
		AddChild(new PantallaFin
		{
			Titulo = $"{NombrePiso} COMPLETADO",
			Detalle = $"SEMILLA {Semilla.ACodigo(GameState.Instance.SemillaPartida)}",
			Pie = "PULSA ENTER PARA JUGAR OTRA VEZ",
		});
		Fundido.Instance.Aclarar(0.8f);
	}
}
