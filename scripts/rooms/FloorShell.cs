using System.Collections.Generic;
using Godot;

/// <summary>
/// El "macizo" de un piso generado: la roca maciza que rodea a las salas, como el marco grueso de muros que
/// llena la pantalla en Isaac. Sin esto, alrededor de cada sala se ve el vacío negro del fondo.
///
/// - Cada celda del mapa mide FloorConfig.CellSize (15 × 10 m) y la sala ocupa el centro (12 × 7.5 m con
///   sus muros). Lo que sobra de la celda se rellena con bloques de piedra de la altura de los muros.
/// - Las celdas vacías alrededor de las salas (un anillo de una celda) se rellenan enteras, así la cámara
///   nunca ve el fondo, ni siquiera en las salas del borde del mapa.
/// - Donde dos salas se conectan, el macizo deja un pasillo del ancho del vano (1.5 m) con piso.
/// - La franja al SUR de cada sala es una losa baja (al ras del piso), no un bloque: la cámara mira desde
///   el sur, y un bloque alto ahí taparía la parte de abajo de la sala (por eso RoomCamera ya esconde el
///   muro sur). Su colisión sí es alta, para que Isaac no salga del pasillo.
/// - Debajo de todo hay un suelo oscuro, por si algún borde queda a la vista.
///
/// No usa modelos nuevos: cajas con la textura de los muros.
///
/// Para que no se confunda con los muros de las salas (antes era la misma piedra a la misma altura y en las
/// esquinas no se veía dónde terminaba un muro y empezaba el macizo):
/// - El macizo es más bajo que los muros (AlturaMacizo): desde la cámara se ve el canto del muro asomando.
/// - Es más oscuro y con la piedra a otra escala.
/// - Cada sala lleva un contorno negro sobre el borde de afuera de sus muros (norte, este y oeste; el sur
///   lo esconde la cámara), como el contorno negro marcado del resto del arte.
/// </summary>
public static class FloorShell
{
	/// <summary>Altura de los muros del kit (muro_estandar.blend).</summary>
	public const float AlturaMuro = 2.7f;

	/// <summary>Altura visible del macizo: más baja que los muros para que el borde de cada sala se note.
	/// (La colisión sigue siendo de AlturaMuro.)</summary>
	public const float AlturaMacizo = 2.25f;

	/// <summary>Grosor del contorno negro sobre el borde de afuera de los muros de cada sala.</summary>
	public const float GrosorContorno = 0.08f;

	/// <summary>Ancho del pasillo entre dos salas: la abertura del vano.</summary>
	public const float AnchoPasillo = 1.5f;

	private static StandardMaterial3D _piedra;
	private static StandardMaterial3D _suelo;
	private static StandardMaterial3D _pasillo;
	private static StandardMaterial3D _losa;
	private static StandardMaterial3D _contorno;

	/// <summary>Arma el macizo del piso dentro de "padre". medioExterior = mitad de la sala con sus muros (X, Z).</summary>
	public static void Construir(Node3D padre, FloorLayout mapa, Vector2 celda, Vector2 medioExterior)
	{
		CrearMateriales();

		Vector2I min = new Vector2I(int.MaxValue, int.MaxValue);
		Vector2I max = new Vector2I(int.MinValue, int.MinValue);
		foreach (Vector2I c in mapa.Cells.Keys)
		{
			min = new Vector2I(Mathf.Min(min.X, c.X), Mathf.Min(min.Y, c.Y));
			max = new Vector2I(Mathf.Max(max.X, c.X), Mathf.Max(max.Y, c.Y));
		}
		min -= Vector2I.One;
		max += Vector2I.One;

		float cx = celda.X / 2f, cz = celda.Y / 2f;
		float ox = medioExterior.X, oz = medioExterior.Y;
		float w = AnchoPasillo / 2f;

		for (int y = min.Y; y <= max.Y; y++)
		{
			for (int x = min.X; x <= max.X; x++)
			{
				Vector2I c = new Vector2I(x, y);
				Vector3 centro = mapa.ToWorld(c, celda);

				if (!mapa.Cells.ContainsKey(c))
				{
					// Celda sin sala: solo hace falta si toca (también en diagonal) a una sala.
					if (TocaSala(mapa, c))
					{
						Bloque(padre, centro, -cx, cx, -cz, cz);
					}
					continue;
				}

				Contorno(padre, centro, ox, oz);

				// Franjas norte y sur: todo el ancho de la celda.
				Franja(padre, centro, -cx, cx, -cz, -oz, mapa.HasNeighbor(c, FloorLayout.North), true, w);
				Franja(padre, centro, -cx, cx, oz, cz, mapa.HasNeighbor(c, FloorLayout.South), true, w, bajo: true);
				// Franjas oeste y este: solo a lo largo de la sala (las esquinas ya las cubren norte y sur).
				Franja(padre, centro, -cx, -ox, -oz, oz, mapa.HasNeighbor(c, FloorLayout.West), false, w);
				Franja(padre, centro, ox, cx, -oz, oz, mapa.HasNeighbor(c, FloorLayout.East), false, w);
			}
		}

		// Suelo oscuro bajo todo el mapa.
		Vector3 a = mapa.ToWorld(min, celda) - new Vector3(cx, 0, cz);
		Vector3 b = mapa.ToWorld(max, celda) + new Vector3(cx, 0, cz);
		padre.AddChild(new MeshInstance3D
		{
			Name = "Suelo",
			Mesh = new PlaneMesh { Size = new Vector2(b.X - a.X, b.Z - a.Z) },
			Position = new Vector3((a.X + b.X) / 2f, -0.02f, (a.Z + b.Z) / 2f),
			MaterialOverride = _suelo,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private static bool TocaSala(FloorLayout mapa, Vector2I c)
	{
		for (int dy = -1; dy <= 1; dy++)
		{
			for (int dx = -1; dx <= 1; dx++)
			{
				if (mapa.Cells.ContainsKey(c + new Vector2I(dx, dy)))
				{
					return true;
				}
			}
		}
		return false;
	}

	// Una franja del macizo. Si hay sala vecina de ese lado, se parte en dos y en medio va el pasillo.
	// horizontal = la franja corre a lo largo de X (norte/sur); si no, a lo largo de Z (este/oeste).
	private static void Franja(Node3D padre, Vector3 centro, float x0, float x1, float z0, float z1, bool pasillo, bool horizontal, float w, bool bajo = false)
	{
		if (!pasillo)
		{
			Bloque(padre, centro, x0, x1, z0, z1, bajo);
			return;
		}

		if (horizontal)
		{
			Bloque(padre, centro, x0, -w, z0, z1, bajo);
			Bloque(padre, centro, w, x1, z0, z1, bajo);
			Piso(padre, centro, -w, w, z0, z1);
		}
		else
		{
			Bloque(padre, centro, x0, x1, z0, -w);
			Bloque(padre, centro, x0, x1, w, z1);
			Piso(padre, centro, x0, x1, -w, w);
		}
	}

	// bajo = losa al ras del piso (se ve, no tapa) con colisión de muro entero (no se puede pasar).
	private static void Bloque(Node3D padre, Vector3 centro, float x0, float x1, float z0, float z1, bool bajo = false)
	{
		if (x1 - x0 < 0.01f || z1 - z0 < 0.01f)
		{
			return;
		}
		Vector3 tamano = new Vector3(x1 - x0, AlturaMuro, z1 - z0);
		// Lo que se ve es más bajo que la colisión: el bloque visible se apoya en el piso.
		Vector3 tamanoVisible = new Vector3(tamano.X, AlturaMacizo, tamano.Z);
		StaticBody3D bloque = new StaticBody3D
		{
			Name = bajo ? "Losa" : "Macizo",
			Position = centro + new Vector3((x0 + x1) / 2f, AlturaMuro / 2f, (z0 + z1) / 2f),
		};
		const float alturaLosa = 0.1f;
		bloque.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = bajo ? new Vector3(tamano.X, alturaLosa, tamano.Z) : tamanoVisible },
			Position = bajo
				? new Vector3(0, -AlturaMuro / 2f - alturaLosa / 2f + 0.001f, 0)
				: new Vector3(0, -AlturaMuro / 2f + AlturaMacizo / 2f, 0),
			MaterialOverride = bajo ? _losa : _piedra,
		});
		bloque.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = tamano } });
		padre.AddChild(bloque);
	}

	// Contorno negro arriba del borde de afuera de los muros de una sala: tres listones (norte, este y oeste)
	// a la altura del remate del muro. Marca dónde termina la sala y empieza el macizo.
	private static void Contorno(Node3D padre, Vector3 centro, float ox, float oz)
	{
		float g = GrosorContorno;
		float y = AlturaMuro + g / 2f;
		// Norte: de esquina a esquina, por fuera de la cara exterior del muro.
		Liston(padre, centro + new Vector3(0, y, -oz - g / 2f), new Vector3(2 * ox + 2 * g, g, g));
		// Este y oeste: a lo largo de la sala, hasta la cara de adentro del muro sur. El muro sur lo esconde la
		// cámara: si el listón llegara hasta el borde de afuera, quedaría colgando como una raya negra.
		const float muroSur = 0.5f;
		float largo = 2 * oz - muroSur;
		Liston(padre, centro + new Vector3(ox + g / 2f, y, -muroSur / 2f), new Vector3(g, g, largo));
		Liston(padre, centro + new Vector3(-ox - g / 2f, y, -muroSur / 2f), new Vector3(g, g, largo));
	}

	private static void Liston(Node3D padre, Vector3 posicion, Vector3 tamano)
	{
		padre.AddChild(new MeshInstance3D
		{
			Name = "Contorno",
			Mesh = new BoxMesh { Size = tamano },
			Position = posicion,
			MaterialOverride = _contorno,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}

	private static void Piso(Node3D padre, Vector3 centro, float x0, float x1, float z0, float z1)
	{
		padre.AddChild(new MeshInstance3D
		{
			Name = "PisoPasillo",
			Mesh = new BoxMesh { Size = new Vector3(x1 - x0, 0.1f, z1 - z0) },
			Position = centro + new Vector3((x0 + x1) / 2f, -0.05f, (z0 + z1) / 2f),
			MaterialOverride = _pasillo,
		});
		// Colisión del piso del pasillo (por si algo cae ahí): una caja delgada en la capa Mundo.
		StaticBody3D suelo = new StaticBody3D { Position = centro + new Vector3((x0 + x1) / 2f, -0.05f, (z0 + z1) / 2f) };
		suelo.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(x1 - x0, 0.1f, z1 - z0) } });
		padre.AddChild(suelo);
	}

	private static void CrearMateriales()
	{
		if (_piedra != null)
		{
			return;
		}
		Texture2D muro = GD.Load<Texture2D>("res://assets/texturas/T_Muro_Piedra.png");
		Texture2D piso = GD.Load<Texture2D>("res://assets/texturas/T_Piso_Sotano.png");

		// Más oscura que los muros y con la piedra más grande (escala 0.35 en vez de 0.5), para que no parezca
		// la continuación del muro.
		_piedra = new StandardMaterial3D
		{
			AlbedoTexture = muro,
			AlbedoColor = new Color(0.3f, 0.26f, 0.24f),
			TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
			Uv1Triplanar = true,
			Uv1Scale = new Vector3(0.35f, 0.35f, 0.35f),
		};
		_contorno = new StandardMaterial3D
		{
			AlbedoColor = new Color(0.04f, 0.03f, 0.025f),
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		};
		_losa = new StandardMaterial3D
		{
			AlbedoTexture = muro,
			AlbedoColor = new Color(0.3f, 0.25f, 0.22f),
			TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
			Uv1Triplanar = true,
			Uv1Scale = new Vector3(0.5f, 0.5f, 0.5f),
		};
		_suelo = new StandardMaterial3D
		{
			AlbedoTexture = muro,
			AlbedoColor = new Color(0.22f, 0.18f, 0.16f),
			TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
			Uv1Triplanar = true,
			Uv1Scale = new Vector3(0.5f, 0.5f, 0.5f),
		};
		_pasillo = new StandardMaterial3D
		{
			AlbedoTexture = piso,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
			Uv1Triplanar = true,
			Uv1Scale = new Vector3(0.5f, 0.5f, 0.5f),
		};

		// Un poco de brillo propio: las caras en sombra (las que miran a la cámara y la losa bajo el muro sur
		// escondido) quedan oscuras pero nunca negras, que es justo lo que se quería quitar.
		foreach (StandardMaterial3D m in new[] { _piedra, _losa, _suelo })
		{
			m.EmissionEnabled = true;
			m.EmissionTexture = m.AlbedoTexture;
			m.Emission = m.AlbedoColor;
			m.EmissionEnergyMultiplier = 0.08f;
		}
	}
}
