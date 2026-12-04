using System.Collections.Generic;
using Godot;

/// <summary>
/// Minimapa, arriba a la derecha (va dentro de scenes/ui/hud.tscn, nodo "Minimapa").
///
/// Como en Isaac: al empezar el piso solo se ve la sala inicial y sus vecinas. Cada sala que Isaac visita
/// se marca, y se descubren sus vecinas.
/// - Sala actual: blanca. Visitada: gris claro. Vista pero sin visitar: gris oscuro.
/// - Jefe (rojo) y tesoro (amarillo) llevan su ícono en cuanto se ven.
/// - Las puertas entre salas visitadas se dibujan como una rayita entre las dos.
///
/// Se dibuja con rectángulos en píxeles de arte (Escala px de pantalla cada uno), igual que el resto del HUD.
/// Escucha FloorLoader.PisoArmado y FloorLoader.MapaCambio; no conoce las salas, solo el FloorLayout.
/// </summary>
public partial class Minimap : Control
{
	/// <summary>Tamaño de cada píxel del minimapa en pantalla (el HUD usa 3).</summary>
	[Export] public int Escala { get; set; } = 3;

	private const int Ancho = 9;    // sala en píxeles de arte
	private const int Alto = 7;
	private const int Paso = 12;    // de una sala a la siguiente: contorno de 1 px a cada lado y 1 px de hueco
	private const int PasoY = 10;
	private const int Margen = 2;

	private static readonly Color Fondo = new Color(0, 0, 0, 0.5f);
	private static readonly Color Contorno = new Color(0.07f, 0.05f, 0.04f);
	private static readonly Color Actual = new Color(1, 1, 1);
	private static readonly Color Visitada = new Color(0.62f, 0.6f, 0.58f);
	private static readonly Color Vista = new Color(0.3f, 0.29f, 0.28f);
	private static readonly Color Jefe = new Color(0.85f, 0.12f, 0.1f);
	private static readonly Color Tesoro = new Color(1f, 0.82f, 0.2f);

	private FloorLoader _piso;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		FloorLoader.PisoArmado += Actualizar;
		FloorLoader.MapaCambio += Actualizar;
		if (GetTree().CurrentScene is FloorLoader piso && piso.Mapa != null)
		{
			Actualizar(piso);
		}
	}

	public override void _ExitTree()
	{
		FloorLoader.PisoArmado -= Actualizar;
		FloorLoader.MapaCambio -= Actualizar;
	}

	private void Actualizar(FloorLoader piso)
	{
		_piso = piso;
		QueueRedraw();
	}

	// Salas que se muestran: las visitadas y sus vecinas.
	private HashSet<Vector2I> Conocidas()
	{
		HashSet<Vector2I> conocidas = new HashSet<Vector2I>();
		foreach (Vector2I v in _piso.Visitadas)
		{
			conocidas.Add(v);
			foreach (Vector2I d in FloorLayout.Directions)
			{
				if (_piso.Mapa.Cells.ContainsKey(v + d))
				{
					conocidas.Add(v + d);
				}
			}
		}
		return conocidas;
	}

	public override void _Draw()
	{
		if (_piso?.Mapa == null)
		{
			return;
		}

		HashSet<Vector2I> conocidas = Conocidas();
		Vector2I min = new Vector2I(int.MaxValue, int.MaxValue), max = new Vector2I(int.MinValue, int.MinValue);
		foreach (Vector2I c in conocidas)
		{
			min = new Vector2I(Mathf.Min(min.X, c.X), Mathf.Min(min.Y, c.Y));
			max = new Vector2I(Mathf.Max(max.X, c.X), Mathf.Max(max.Y, c.Y));
		}

		int anchoArte = (max.X - min.X) * Paso + Ancho + 2 * Margen;
		int altoArte = (max.Y - min.Y) * PasoY + Alto + 2 * Margen;

		// Pegado a la esquina superior derecha: el control crece hacia la izquierda.
		CustomMinimumSize = new Vector2(anchoArte, altoArte) * Escala;
		Size = CustomMinimumSize;
		Position = new Vector2(-Size.X, 0);

		Rect(0, 0, anchoArte, altoArte, Fondo);

		// Rayitas de las puertas entre salas visitadas y sus vecinas.
		foreach (Vector2I c in _piso.Visitadas)
		{
			int x = Margen + (c.X - min.X) * Paso, y = Margen + (c.Y - min.Y) * PasoY;
			if (conocidas.Contains(c + FloorLayout.East) && _piso.Mapa.Cells.ContainsKey(c + FloorLayout.East))
			{
				Rect(x + Ancho, y + Alto / 2, Paso - Ancho, 1, Visitada);
			}
			if (conocidas.Contains(c + FloorLayout.West) && _piso.Mapa.Cells.ContainsKey(c + FloorLayout.West))
			{
				Rect(x - (Paso - Ancho), y + Alto / 2, Paso - Ancho, 1, Visitada);
			}
			if (conocidas.Contains(c + FloorLayout.South) && _piso.Mapa.Cells.ContainsKey(c + FloorLayout.South))
			{
				Rect(x + Ancho / 2, y + Alto, 1, PasoY - Alto, Visitada);
			}
			if (conocidas.Contains(c + FloorLayout.North) && _piso.Mapa.Cells.ContainsKey(c + FloorLayout.North))
			{
				Rect(x + Ancho / 2, y - (PasoY - Alto), 1, PasoY - Alto, Visitada);
			}
		}

		foreach (Vector2I c in conocidas)
		{
			int x = Margen + (c.X - min.X) * Paso, y = Margen + (c.Y - min.Y) * PasoY;
			Color color = c == _piso.CeldaActual ? Actual : (_piso.Visitadas.Contains(c) ? Visitada : Vista);
			Rect(x - 1, y - 1, Ancho + 2, Alto + 2, Contorno);
			Rect(x, y, Ancho, Alto, color);

			RoomType tipo = _piso.Mapa.Cells[c];
			if (tipo == RoomType.Boss)
			{
				// Calavera: cráneo de 5 × 3 con dos ojos huecos y la mandíbula abajo.
				Rect(x + 2, y + 1, 5, 3, Jefe);
				Rect(x + 3, y + 4, 3, 2, Jefe);
				Rect(x + 3, y + 2, 1, 1, Contorno);
				Rect(x + 5, y + 2, 1, 1, Contorno);
				Rect(x + 4, y + 5, 1, 1, Contorno);
			}
			else if (tipo == RoomType.Treasure)
			{
				// Corona: base de 7 × 2 y tres puntas.
				Rect(x + 1, y + 4, 7, 2, Tesoro);
				Rect(x + 1, y + 1, 1, 3, Tesoro);
				Rect(x + 4, y + 1, 1, 3, Tesoro);
				Rect(x + 7, y + 1, 1, 3, Tesoro);
				Rect(x + 2, y + 3, 5, 1, Tesoro);
			}
		}
	}

	private void Rect(int x, int y, int w, int h, Color color)
	{
		DrawRect(new Rect2(x * Escala, y * Escala, w * Escala, h * Escala), color);
	}
}
