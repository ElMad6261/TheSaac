using System.Collections.Generic;
using Godot;

/// <summary>
/// Llena una sala con una distribución del catálogo del XML (RoomCatalog): rocas, vasijas, púas, fuegos,
/// vacíos, llaves, bombas y cofres, cada uno en su casilla de la cuadrícula de 13 × 7 de Isaac.
///
/// Solo usa piezas que ya existen en el proyecto (más la llave, el cofre y los vacíos). Los enemigos del XML
/// no se traen: se descartaron al importar.
///
/// Todo lo que se crea cuelga del nodo "Contenido" de la sala, así se distingue de lo que trae la escena.
/// </summary>
public static class RoomPopulator
{
	private static readonly PackedScene Roca = GD.Load<PackedScene>("res://scenes/props/roca.tscn");
	private static readonly PackedScene Vasija = GD.Load<PackedScene>("res://scenes/props/vasija.tscn");
	private static readonly PackedScene Puas = GD.Load<PackedScene>("res://scenes/props/puas.tscn");
	private static readonly PackedScene Fuego = GD.Load<PackedScene>("res://scenes/props/antorcha_pie.tscn");
	private static readonly PackedScene Llave = GD.Load<PackedScene>("res://scenes/items/llave_recogible.tscn");
	private static readonly PackedScene Bomba = GD.Load<PackedScene>("res://scenes/items/bomba_recogible.tscn");
	private static readonly PackedScene Cofre = GD.Load<PackedScene>("res://scenes/props/cofre.tscn");

	/// <summary>Escala de rocas y vasijas: la roca mide 0.9 m y una casilla 0.81 m de ancho; así entre dos
	/// rocas separadas por una casilla siempre pasa Isaac (0.7 m de ancho).</summary>
	private const float EscalaObstaculo = 0.85f;

	/// <summary>Probabilidad de que una moneda del XML se convierta en llave (no hay monedas en el juego).</summary>
	private const double MonedaALlave = 0.25;

	/// <summary>Probabilidad de que un recogible "al azar" del XML sea llave (si no, bomba).</summary>
	private const double AzarALlave = 0.6;

	/// <summary>Tamaño de una casilla en metros (X, Z) para una sala con ese interior.</summary>
	public static Vector2 TamanoCasilla(Room sala)
	{
		return new Vector2(sala.HalfSize.X * 2f / RoomCatalog.Columnas, sala.HalfSize.Y * 2f / RoomCatalog.Filas);
	}

	/// <summary>Centro de la casilla (x, y) en coordenadas locales de la sala.</summary>
	public static Vector3 Posicion(Room sala, int x, int y)
	{
		Vector2 c = TamanoCasilla(sala);
		return new Vector3(-sala.HalfSize.X + (x + 0.5f) * c.X, 0f, -sala.HalfSize.Y + (y + 0.5f) * c.Y);
	}

	/// <summary>Pone el contenido de la variante en la sala. Devuelve cuántas llaves puso.</summary>
	public static int Llenar(Room sala, RoomCatalog.Variante variante, Rng rng)
	{
		Node3D contenido = NodoContenido(sala);
		HashSet<Vector2I> vacios = new HashSet<Vector2I>();
		List<(Vector2I Casilla, char Codigo)> cosas = new List<(Vector2I, char)>();

		foreach (RoomCatalog.Casilla casilla in variante.Casillas)
		{
			char codigo = RoomCatalog.ElegirOpcion(casilla, rng);
			Vector2I pos = new Vector2I(casilla.X, casilla.Y);
			if (codigo == 'H')
			{
				vacios.Add(pos);
			}
			else
			{
				cosas.Add((pos, codigo));
			}
		}

		// Los vacíos se arman juntos: el borde de cada uno depende de si sus vecinos también son vacío.
		foreach (Vector2I pos in vacios)
		{
			contenido.AddChild(CrearVacio(sala, pos, vacios));
		}

		int llaves = 0;
		foreach ((Vector2I pos, char codigo) in cosas)
		{
			Node3D nodo = Crear(codigo, rng);
			if (nodo == null)
			{
				continue;
			}
			if (nodo is KeyPickup)
			{
				llaves++;
			}
			nodo.Position = Posicion(sala, pos.X, pos.Y);
			contenido.AddChild(nodo);
		}
		return llaves;
	}

	/// <summary>Pone una llave en una casilla libre de la sala que no esté en el paso entre puertas.
	/// Devuelve false si la sala no tiene sitio.</summary>
	public static bool PonerLlave(Room sala, RoomCatalog.Variante variante, Rng rng)
	{
		HashSet<Vector2I> ocupadas = new HashSet<Vector2I>();
		if (variante != null)
		{
			foreach (RoomCatalog.Casilla c in variante.Casillas)
			{
				ocupadas.Add(new Vector2I(c.X, c.Y));
			}
		}

		List<Vector2I> libres = new List<Vector2I>();
		for (int y = 1; y < RoomCatalog.Filas - 1; y++)
		{
			for (int x = 1; x < RoomCatalog.Columnas - 1; x++)
			{
				// Fuera de la cruz central (el paso de puerta a puerta) y sin nada encima.
				if (x == RoomCatalog.Columnas / 2 || y == RoomCatalog.Filas / 2 || ocupadas.Contains(new Vector2I(x, y)))
				{
					continue;
				}
				// Que se pueda llegar: al menos una vecina libre.
				bool alcanzable = false;
				foreach (Vector2I d in FloorLayout.Directions)
				{
					if (!ocupadas.Contains(new Vector2I(x, y) + d))
					{
						alcanzable = true;
					}
				}
				if (alcanzable)
				{
					libres.Add(new Vector2I(x, y));
				}
			}
		}

		if (libres.Count == 0)
		{
			return false;
		}

		Vector2I elegida = libres[rng.Next(libres.Count)];
		Node3D llave = Llave.Instantiate<Node3D>();
		llave.Position = Posicion(sala, elegida.X, elegida.Y);
		NodoContenido(sala).AddChild(llave);
		return true;
	}

	private static Node3D NodoContenido(Room sala)
	{
		Node3D contenido = sala.GetNodeOrNull<Node3D>("Contenido");
		if (contenido == null)
		{
			contenido = new Node3D { Name = "Contenido" };
			sala.AddChild(contenido);
		}
		return contenido;
	}

	private static Node3D Crear(char codigo, Rng rng)
	{
		switch (codigo)
		{
			case 'R':
				return Obstaculo(Roca, rng);
			case 'V':
				return Obstaculo(Vasija, rng);
			case 'P':
				return Puas.Instantiate<Node3D>();
			case 'F':
				return Fuego.Instantiate<Node3D>();
			case 'K':
				return Llave.Instantiate<Node3D>();
			case 'B':
				return Bomba.Instantiate<Node3D>();
			case 'C':
			case 'L':
				Chest cofre = Cofre.Instantiate<Chest>();
				cofre.ConLlave = codigo == 'L';
				cofre.Semilla = (uint)rng.NextULong();
				return cofre;
			case '?':
				return (rng.Chance(AzarALlave) ? Llave : Bomba).Instantiate<Node3D>();
			case 'M':
				return rng.Chance(MonedaALlave) ? Llave.Instantiate<Node3D>() : null;
			default:
				return null;
		}
	}

	private static Node3D Obstaculo(PackedScene escena, Rng rng)
	{
		Node3D nodo = escena.Instantiate<Node3D>();
		nodo.Scale = Vector3.One * EscalaObstaculo;
		// Un giro de 0/90/180/270° para que las rocas iguales no se vean todas idénticas.
		nodo.RotationDegrees = new Vector3(0, 90 * rng.Next(4), 0);
		return nodo;
	}

	// ---------------------------------------------------------------- vacíos

	private static readonly StandardMaterial3D MaterialFondo = new StandardMaterial3D
	{
		AlbedoColor = new Color(0.012f, 0.008f, 0.006f),
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
	};

	private static readonly StandardMaterial3D MaterialPared = new StandardMaterial3D
	{
		AlbedoColor = new Color(0.16f, 0.1f, 0.075f),
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
	};

	private static readonly StandardMaterial3D MaterialBorde = new StandardMaterial3D
	{
		AlbedoColor = new Color(0.07f, 0.045f, 0.035f),
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
	};

	/// <summary>
	/// Un vacío (precipicio) de una casilla. No hay modelo: es un hueco negro pintado sobre el piso, con la
	/// pared del fondo del pozo (el lado norte, el que ve la cámara desde el sur) en café oscuro para que se
	/// lea la profundidad, y un borde fino en los lados que no siguen en otro vacío. Isaac no puede pisarlo:
	/// lleva una caja de colisión en la capa Mundo.
	/// </summary>
	private static Node3D CrearVacio(Room sala, Vector2I pos, HashSet<Vector2I> vacios)
	{
		Vector2 c = TamanoCasilla(sala);
		StaticBody3D vacio = new StaticBody3D { Name = $"Vacio_{pos.X}_{pos.Y}", Position = Posicion(sala, pos.X, pos.Y) };
		vacio.AddToGroup("vacios");

		vacio.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(c.X, 1.2f, c.Y) },
			Position = new Vector3(0, 0.6f, 0),
		});

		// Fondo negro, apenas sobre el piso para que no parpadee con él.
		vacio.AddChild(Plano(new Vector2(c.X, c.Y), Vector3.Up * 0.004f, MaterialFondo));

		// Pared del fondo: solo si al norte no sigue el vacío.
		if (!vacios.Contains(pos + FloorLayout.North))
		{
			float alto = c.Y * 0.32f;
			vacio.AddChild(Plano(new Vector2(c.X, alto), new Vector3(0, 0.005f, -c.Y / 2f + alto / 2f), MaterialPared));
		}

		// Borde fino en los costados que dan al piso.
		const float grosor = 0.05f;
		if (!vacios.Contains(pos + FloorLayout.South))
		{
			vacio.AddChild(Plano(new Vector2(c.X, grosor), new Vector3(0, 0.006f, c.Y / 2f - grosor / 2f), MaterialBorde));
		}
		if (!vacios.Contains(pos + FloorLayout.East))
		{
			vacio.AddChild(Plano(new Vector2(grosor, c.Y), new Vector3(c.X / 2f - grosor / 2f, 0.006f, 0), MaterialBorde));
		}
		if (!vacios.Contains(pos + FloorLayout.West))
		{
			vacio.AddChild(Plano(new Vector2(grosor, c.Y), new Vector3(-c.X / 2f + grosor / 2f, 0.006f, 0), MaterialBorde));
		}
		return vacio;
	}

	private static MeshInstance3D Plano(Vector2 tamano, Vector3 posicion, Material material)
	{
		return new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = tamano },
			Position = posicion,
			MaterialOverride = material,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
	}
}
