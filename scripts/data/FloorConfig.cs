using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Datos de un piso (Basement 1, Basement 2...). Se guarda como .tres en data/floors/ y lo lee FloorGenerator.
/// </summary>
[GlobalClass]
public partial class FloorConfig : Resource
{
	/// <summary>Nombre del piso, solo para mostrarlo.</summary>
	[Export] public string FloorName { get; set; } = "Basement 1";

	/// <summary>Cuántas salas tiene el piso (contando inicio, tesoro y jefe).</summary>
	[Export(PropertyHint.Range, "3,20,1")] public int RoomCount { get; set; } = 7;

	/// <summary>Tamaño de la cuadrícula donde crece el mapa, en celdas (columnas, filas). La sala inicial va al centro.</summary>
	[Export] public Vector2I GridSize { get; set; } = new Vector2I(9, 8);

	/// <summary>Probabilidad de que se abra una sala vecina cuando el generador lo intenta (0.5 = una tirada al 50 %).</summary>
	[Export(PropertyHint.Range, "0.1,1,0.05")] public float SpawnChance { get; set; } = 0.5f;

	/// <summary>Separación entre salas en el nivel, en metros (X, Z). Es la regla del proyecto: 12 m en X y 8 m en Z.</summary>
	[Export] public Vector2 CellSize { get; set; } = new Vector2(12, 8);

	/// <summary>Salas que puede usar este piso (varias normales, una de inicio, una de tesoro, una de jefe...).</summary>
	[Export] public Godot.Collections.Array<RoomData> Rooms { get; set; } = new Godot.Collections.Array<RoomData>();

	/// <summary>Salas del piso 1 sin contar la parte que crece: el original usa 5.</summary>
	[Export(PropertyHint.Range, "3,20,1")] public int SalasBase { get; set; } = 5;

	/// <summary>Tope de salas por piso (el original usa 20).</summary>
	[Export(PropertyHint.Range, "3,30,1")] public int SalasMaximas { get; set; } = 20;

	/// <summary>Nombre del piso sin el número: "Basement" → "BASEMENT 1", "BASEMENT 2"...</summary>
	[Export] public string NombreBase { get; set; } = "Basement";

	/// <summary>La puerta del tesoro necesita una llave (el generador asegura que haya al menos una en el piso).</summary>
	[Export] public bool TesoroConLlave { get; set; } = true;

	/// <summary>
	/// Salas del piso N, con la fórmula del original: SalasBase + N·10/3 + (0 o 1), hasta SalasMaximas.
	/// Piso 1: 8 o 9 salas; piso 2: 11 o 12; piso 3: 15 o 16.
	/// </summary>
	public int CantidadSalas(int piso, Rng rng)
	{
		return Mathf.Min(SalasMaximas, SalasBase + piso * 10 / 3 + rng.Next(2));
	}

	/// <summary>Dificultad máxima de las distribuciones del XML para ese piso (el XML usa 0, 1, 5, 10, 15 y 20).</summary>
	public int DificultadMaxima(int piso)
	{
		return piso <= 1 ? 5 : (piso == 2 ? 10 : 20);
	}

	/// <summary>Elige al azar una sala del tipo pedido. Devuelve null si el piso no tiene ninguna de ese tipo.</summary>
	public RoomData PickRoom(RoomType type, Rng rng)
	{
		List<RoomData> options = new List<RoomData>();
		foreach (RoomData room in Rooms)
		{
			if (room != null && room.Type == type)
			{
				options.Add(room);
			}
		}

		return options.Count == 0 ? null : options[rng.Next(options.Count)];
	}
}
