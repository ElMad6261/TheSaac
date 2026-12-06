using Godot;

/// <summary>
/// Pantalla de fin de partida, con tres textos centrados: título, detalle y pie ("PULSA ENTER PARA...").
/// Con Enter empieza una partida nueva desde Basement 1. Se usa para las dos formas de terminar:
/// - Al abrir el cofre final del último piso (FloorLoader.FinDePartida): "BASEMENT 2 COMPLETADO", fondo negro.
/// - Al morir (PlayerHurt.OnMurio): "MORISTE" en rojo, sobre el nivel congelado con el fondo semitransparente.
///
/// Se arma por código y no como escena porque son tres textos. Usa la fuente pixelada del HUD
/// (assets/ui/fuente_pixel.png: solo mayúsculas, números y signos ASCII; no tiene "¡" ni tildes) escalada por
/// un entero, como el cartel del piso. Las propiedades se ponen al crearla, antes de AddChild.
/// </summary>
public partial class PantallaFin : CanvasLayer
{
	/// <summary>Texto grande de arriba ("BASEMENT 2 COMPLETADO", "MORISTE").</summary>
	public string Titulo { get; set; } = "FIN";

	/// <summary>Color del título.</summary>
	public Color ColorTitulo { get; set; } = new Color(1f, 0.82f, 0.3f);

	/// <summary>Línea del medio (la semilla de la partida). Vacía = no se muestra.</summary>
	public string Detalle { get; set; } = "";

	/// <summary>Línea de abajo, la que parpadea.</summary>
	public string Pie { get; set; } = "PULSA ENTER PARA JUGAR OTRA VEZ";

	/// <summary>Opacidad del fondo: 1 = negro del todo; menos deja ver el nivel detrás.</summary>
	public float OpacidadFondo { get; set; } = 1f;

	/// <summary>Segundos que tarda en aparecer. 0 = aparece de golpe (cuando ya la trae un Fundido).</summary>
	public float SegundosAparecer { get; set; } = 0f;

	/// <summary>Píxeles de pantalla por píxel de la fuente.</summary>
	private const int Escala = 4;

	private bool _saliendo;

	public override void _Ready()
	{
		Layer = 60;   // encima del HUD; debajo del Fundido (100)

		// Todo cuelga de "raiz" para poder hacer aparecer la pantalla entera con un solo tween de transparencia.
		Control raiz = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		raiz.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(raiz);

		ColorRect fondo = new ColorRect
		{
			Color = new Color(0.03f, 0.02f, 0.02f, OpacidadFondo),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		raiz.AddChild(fondo);

		// Los textos se dibujan a tamaño de fuente (8 px) dentro de un control escalado ×Escala, con filtro
		// Nearest para que los píxeles queden nítidos. El control mide la pantalla dividida por la escala.
		Vector2 pantalla = GetViewport().GetVisibleRect().Size;
		VBoxContainer textos = new VBoxContainer
		{
			Size = pantalla / Escala,
			Scale = Vector2.One * Escala,
			Alignment = BoxContainer.AlignmentMode.Center,
			TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		textos.AddThemeConstantOverride("separation", 6);
		raiz.AddChild(textos);

		textos.AddChild(Texto(Titulo, ColorTitulo));
		if (Detalle != "")
		{
			textos.AddChild(Texto(Detalle, new Color(0.85f, 0.8f, 0.75f)));
		}
		Label pie = Texto(Pie, Colors.White);
		textos.AddChild(pie);

		// El pie parpadea despacio para que se note que hay que hacer algo.
		Tween parpadeo = CreateTween().SetLoops();
		parpadeo.TweenProperty(pie, "modulate:a", 0.25f, 0.6f);
		parpadeo.TweenProperty(pie, "modulate:a", 1f, 0.6f);

		if (SegundosAparecer > 0)
		{
			raiz.Modulate = new Color(1, 1, 1, 0);
			CreateTween().TweenProperty(raiz, "modulate:a", 1f, SegundosAparecer);
		}
	}

	public override void _UnhandledInput(InputEvent evento)
	{
		if (_saliendo || !EsEnter(evento))
		{
			return;
		}
		_saliendo = true;
		// Partida nueva: piso 1, semilla nueva, sin llaves y con las bombas iniciales. Al recargar la escena
		// esta pantalla desaparece junto con el nivel.
		GameState.Instance.NewRun();
		Fundido.Instance.RecargarEscena();
	}

	// Solo Enter (el normal o el del teclado numérico): con E se podía saltar sin querer al abrir el cofre final.
	private static bool EsEnter(InputEvent evento)
	{
		return evento is InputEventKey tecla && tecla.Pressed && !tecla.Echo
			&& (tecla.Keycode == Key.Enter || tecla.Keycode == Key.KpEnter);
	}

	private static Label Texto(string texto, Color color)
	{
		Label label = new Label
		{
			Text = texto,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		label.AddThemeFontOverride("font", GD.Load<Font>("res://assets/ui/fuente_pixel.png"));
		label.AddThemeFontSizeOverride("font_size", 8);
		label.AddThemeColorOverride("font_color", color);
		return label;
	}
}
