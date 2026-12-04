using System.Collections.Generic;
using Godot;

/// <summary>
/// Catálogo de distribuciones de sala que salen del XML de Isaac (data/rooms/xml/contenido_de_isaac.xml).
/// El XML se convierte una vez a JSON con tools/godot/importar_salas_xml.py y este script lee ese JSON
/// (data/rooms/salas_sotano.json). Para agregar salas: actualizar el XML y volver a correr el script.
///
/// Cada variante es la planta de una sala de Isaac: una cuadrícula de 13 × 7 casillas con lo que hay en
/// cada una (roca, vasija, vacío, llave...) y las puertas que admite. Al armar un piso, cada sala normal
/// pide una variante que tenga, como mínimo, las puertas que le tocan en el mapa (las que sobran quedan
/// como muro). La elección es al azar con la semilla de esa sala, pesada por el "weight" del XML.
/// </summary>
public class RoomCatalog
{
	public const int Columnas = 13;
	public const int Filas = 7;

	/// <summary>Una casilla ocupada: posición y, si el XML da varias opciones, cada una con su peso.</summary>
	public class Casilla
	{
		public int X;
		public int Y;
		public List<(char Codigo, float Peso)> Opciones = new List<(char, float)>();
	}

	/// <summary>Una distribución de sala del XML.</summary>
	public class Variante
	{
		public int Numero;
		public int Dificultad;
		public float Peso;
		public bool Norte, Sur, Este, Oeste;
		public List<Casilla> Casillas = new List<Casilla>();
	}

	public List<Variante> Variantes { get; } = new List<Variante>();

	private static readonly Dictionary<string, RoomCatalog> Cache = new Dictionary<string, RoomCatalog>();

	/// <summary>Carga el catálogo (una sola vez por archivo). Devuelve un catálogo vacío si el archivo no existe.</summary>
	public static RoomCatalog Cargar(string ruta)
	{
		if (Cache.TryGetValue(ruta, out RoomCatalog hecho))
		{
			return hecho;
		}

		RoomCatalog catalogo = new RoomCatalog();
		Cache[ruta] = catalogo;

		using FileAccess archivo = FileAccess.Open(ruta, FileAccess.ModeFlags.Read);
		if (archivo == null)
		{
			GD.PushError($"RoomCatalog: no se pudo abrir {ruta}.");
			return catalogo;
		}

		Variant datos = Json.ParseString(archivo.GetAsText());
		foreach (Variant v in datos.AsGodotDictionary()["salas"].AsGodotArray())
		{
			Godot.Collections.Dictionary sala = v.AsGodotDictionary();
			string puertas = sala["p"].AsString();
			Variante variante = new Variante
			{
				Numero = sala["v"].AsInt32(),
				Dificultad = sala["d"].AsInt32(),
				Peso = (float)sala["w"].AsDouble(),
				Norte = puertas.Contains('N'),
				Sur = puertas.Contains('S'),
				Este = puertas.Contains('E'),
				Oeste = puertas.Contains('O'),
			};

			foreach (Variant e in sala["e"].AsGodotArray())
			{
				Godot.Collections.Array entidad = e.AsGodotArray();
				Casilla casilla = new Casilla { X = entidad[0].AsInt32(), Y = entidad[1].AsInt32() };
				if (entidad[2].VariantType == Variant.Type.String)
				{
					casilla.Opciones.Add((entidad[2].AsString()[0], 1f));
				}
				else
				{
					foreach (Variant opcion in entidad[2].AsGodotArray())
					{
						Godot.Collections.Array par = opcion.AsGodotArray();
						casilla.Opciones.Add((par[0].AsString()[0], (float)par[1].AsDouble()));
					}
				}
				variante.Casillas.Add(casilla);
			}

			catalogo.Variantes.Add(variante);
		}

		return catalogo;
	}

	/// <summary>
	/// Elige una variante que tenga al menos esas puertas, con peso y hasta esa dificultad.
	/// Null si no hay ninguna (el catálogo está vacío o no hay salas para esa combinación de puertas).
	/// </summary>
	public Variante Elegir(bool norte, bool sur, bool este, bool oeste, int dificultadMaxima, Rng rng)
	{
		List<Variante> opciones = new List<Variante>();
		float total = 0f;
		foreach (Variante v in Variantes)
		{
			if ((norte && !v.Norte) || (sur && !v.Sur) || (este && !v.Este) || (oeste && !v.Oeste))
			{
				continue;
			}
			if (v.Dificultad > dificultadMaxima)
			{
				continue;
			}
			opciones.Add(v);
			total += v.Peso;
		}

		if (opciones.Count == 0)
		{
			return null;
		}

		double tirada = rng.NextDouble() * total;
		foreach (Variante v in opciones)
		{
			tirada -= v.Peso;
			if (tirada < 0)
			{
				return v;
			}
		}
		return opciones[opciones.Count - 1];
	}

	/// <summary>Elige el contenido de una casilla con varias opciones, según sus pesos.</summary>
	public static char ElegirOpcion(Casilla casilla, Rng rng)
	{
		if (casilla.Opciones.Count == 1)
		{
			return casilla.Opciones[0].Codigo;
		}
		float total = 0f;
		foreach ((char _, float peso) in casilla.Opciones)
		{
			total += peso;
		}
		double tirada = rng.NextDouble() * total;
		foreach ((char codigo, float peso) in casilla.Opciones)
		{
			tirada -= peso;
			if (tirada < 0)
			{
				return codigo;
			}
		}
		return casilla.Opciones[casilla.Opciones.Count - 1].Codigo;
	}
}
