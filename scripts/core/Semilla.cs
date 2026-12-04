using System;

/// <summary>
/// Semillas al estilo de The Binding of Isaac.
///
/// - Una partida tiene UNA semilla (32 bits). Se muestra como un código de 8 caracteres, "K3TR 9BWX",
///   que se puede anotar y volver a escribir para jugar exactamente el mismo recorrido.
/// - El código lleva una suma de verificación: un código mal copiado se rechaza en vez de dar otro mapa.
/// - De la semilla de la partida salen las demás con Derivar(): la del piso N, la de cada sala, la del
///   contenido... Cada cosa usa su propio generador, así que agregar salas al catálogo o cambiar cómo se
///   llena una sala NO cambia el mapa de una semilla vieja.
///
/// El generador de números (Rng) es propio a propósito: System.Random no garantiza la misma secuencia
/// entre versiones de .NET, y la gracia de una semilla es que dé lo mismo en cualquier PC.
/// </summary>
public static class Semilla
{
	// 32 símbolos (5 bits cada uno): A-Z sin I, O, U (se confunden con 1, 0, V) y 1-9 sin el 0.
	private const string Alfabeto = "ABCDEFGHJKLMNPQRSTVWXYZ123456789";

	/// <summary>Una semilla nueva al azar (nunca 0, que significa "sin semilla").</summary>
	public static uint Nueva()
	{
		uint s;
		do
		{
			s = (uint)Godot.GD.Randi();
		}
		while (s == 0);
		return s;
	}

	/// <summary>Mezcla la semilla con un número y una etiqueta para obtener otra semilla independiente.
	/// Ejemplo: Derivar(partida, 2, "piso") es la semilla del piso 2.</summary>
	public static uint Derivar(uint semilla, int numero, string etiqueta)
	{
		ulong h = semilla * 0x9E3779B97F4A7C15UL;
		h ^= (ulong)(uint)numero * 0xC2B2AE3D27D4EB4FUL;
		foreach (char c in etiqueta)
		{
			h = (h ^ c) * 0x100000001B3UL;
		}
		uint r = (uint)(Mezclar(h) >> 32);
		return r == 0 ? 1u : r;
	}

	/// <summary>"K3TR 9BWX": 32 bits de semilla + 8 de verificación = 40 bits = 8 símbolos de 5 bits.</summary>
	public static string ACodigo(uint semilla)
	{
		ulong bits = ((ulong)semilla << 8) | Verificacion(semilla);
		char[] c = new char[9];
		int j = 0;
		for (int i = 7; i >= 0; i--)
		{
			c[j++] = Alfabeto[(int)((bits >> (i * 5)) & 31)];
			if (i == 4)
			{
				c[j++] = ' ';
			}
		}
		return new string(c);
	}

	/// <summary>Lee un código escrito por alguien. Acepta minúsculas y sin espacio. False si no es válido.</summary>
	public static bool DesdeCodigo(string codigo, out uint semilla)
	{
		semilla = 0;
		if (string.IsNullOrWhiteSpace(codigo))
		{
			return false;
		}
		string limpio = codigo.Replace(" ", "").Replace("-", "").ToUpperInvariant();
		if (limpio.Length != 8)
		{
			return false;
		}
		ulong bits = 0;
		foreach (char ch in limpio)
		{
			int v = Alfabeto.IndexOf(ch);
			if (v < 0)
			{
				return false;
			}
			bits = (bits << 5) | (uint)v;
		}
		uint s = (uint)(bits >> 8);
		if ((byte)(bits & 0xFF) != Verificacion(s) || s == 0)
		{
			return false;
		}
		semilla = s;
		return true;
	}

	private static byte Verificacion(uint semilla)
	{
		return (byte)(Mezclar(semilla ^ 0xA5A5A5A5UL) & 0xFF);
	}

	// SplitMix64: revuelve bien los bits, para que semillas parecidas den resultados muy distintos.
	internal static ulong Mezclar(ulong z)
	{
		z += 0x9E3779B97F4A7C15UL;
		z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
		z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
		return z ^ (z >> 31);
	}
}

/// <summary>
/// Generador de números al azar con semilla (xorshift64*). Misma semilla = misma secuencia, en cualquier PC.
/// Es una clase (no struct) para poder pasarlo entre funciones sin copiarlo por accidente.
/// </summary>
public class Rng
{
	private ulong _estado;

	public Rng(uint semilla)
	{
		_estado = Semilla.Mezclar(semilla);
		if (_estado == 0)
		{
			_estado = 0x9E3779B97F4A7C15UL;
		}
	}

	public ulong NextULong()
	{
		_estado ^= _estado >> 12;
		_estado ^= _estado << 25;
		_estado ^= _estado >> 27;
		return _estado * 0x2545F4914F6CDD1DUL;
	}

	/// <summary>Entero entre 0 (incluido) y max (excluido).</summary>
	public int Next(int max)
	{
		return max <= 0 ? 0 : (int)(NextULong() % (ulong)max);
	}

	/// <summary>Entero entre min y max, los dos incluidos.</summary>
	public int Range(int min, int max)
	{
		return min + Next(max - min + 1);
	}

	/// <summary>Número entre 0 (incluido) y 1 (excluido).</summary>
	public double NextDouble()
	{
		return (NextULong() >> 11) * (1.0 / (1UL << 53));
	}

	/// <summary>True con esa probabilidad (0 a 1).</summary>
	public bool Chance(double p)
	{
		return NextDouble() < p;
	}
}
