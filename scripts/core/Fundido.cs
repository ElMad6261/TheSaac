using Godot;

/// <summary>
/// Fundido a negro de toda la pantalla. Autoload (project.godot → Autoload → Fundido), así sobrevive a los
/// cambios y recargas de escena y el fundido no se corta a la mitad.
///
/// - Al arrancar el juego la pantalla empieza en negro y se aclara sola en cuanto la primera escena terminó
///   de armarse (sirve igual para nivel_prueba y para nivel_aleatorio).
/// - Oscurecer() / Aclarar() devuelven el Tween, para esperar a que termine:
///   await ToSignal(Fundido.Instance.Oscurecer(), Tween.SignalName.Finished);
/// - RecargarEscena(): oscurece, recarga el nivel y vuelve a aclarar (al morir, al jugar otra vez).
///
/// - Mantener R: reinicia la partida con una semilla nueva (como en Isaac). Mientras se mantiene, la pantalla
///   se va oscureciendo; si se suelta antes de tiempo, se cancela.
///
/// Va en una capa alta (100) para quedar encima del HUD, del minimapa y de la pantalla de fin.
/// </summary>
public partial class Fundido : CanvasLayer
{
	public static Fundido Instance { get; private set; }

	/// <summary>Segundos que tarda en aclararse la pantalla al abrir el juego.</summary>
	[Export] public float SegundosAlArrancar { get; set; } = 0.8f;

	private ColorRect _negro;
	private Tween _tween;
	private bool _recargando;

	/// <summary>Segundos que hay que mantener R para reiniciar con semilla nueva.</summary>
	[Export] public float SegundosMantenerR { get; set; } = 1.0f;

	/// <summary>Cuánto se oscurece la pantalla mientras se mantiene R, justo antes de reiniciar (0 a 1).</summary>
	private const float OscuridadMaximaR = 0.6f;

	private float _segundosR;

	public override void _EnterTree()
	{
		Instance = this;
	}

	public override void _Ready()
	{
		Layer = 100;
		// Que el fundido siga corriendo aunque algún día se pause el juego.
		ProcessMode = ProcessModeEnum.Always;

		_negro = new ColorRect
		{
			Name = "Negro",
			Color = Colors.Black,                          // empieza tapando todo
			MouseFilter = Control.MouseFilterEnum.Ignore,  // no se come los clics
		};
		_negro.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_negro);

		// Diferido: los autoloads arrancan antes que la escena principal. Al final de este primer fotograma
		// la escena (y el piso generado, que se arma en su _Ready) ya está lista, y recién ahí se aclara.
		Callable.From(() => Aclarar(SegundosAlArrancar)).CallDeferred();
	}

	public override void _Process(double delta)
	{
		if (_recargando)
		{
			_segundosR = 0f;
			return;
		}

		if (Input.IsPhysicalKeyPressed(Key.R))
		{
			if (_segundosR == 0f)
			{
				_tween?.Kill();   // que el oscurecido lo controle el tiempo que se mantiene R
			}
			_segundosR += (float)delta;
			float progreso = Mathf.Clamp(_segundosR / SegundosMantenerR, 0f, 1f);
			Color c = _negro.Color;
			c.A = Mathf.Max(c.A, progreso * OscuridadMaximaR);
			_negro.Color = c;

			if (progreso >= 1f)
			{
				_segundosR = 0f;
				// Partida nueva: piso 1, semilla nueva, sin llaves y con las bombas iniciales.
				GameState.Instance.NewRun();
				RecargarEscena(0.3f);
			}
		}
		else if (_segundosR > 0f)
		{
			// Se soltó antes de tiempo: se cancela y la pantalla vuelve a aclararse.
			_segundosR = 0f;
			Aclarar(0.2f);
		}
	}

	/// <summary>Lleva la pantalla a negro en esos segundos.</summary>
	public Tween Oscurecer(float segundos = 0.5f)
	{
		return IrA(1f, segundos);
	}

	/// <summary>Quita el negro en esos segundos.</summary>
	public Tween Aclarar(float segundos = 0.7f)
	{
		return IrA(0f, segundos);
	}

	/// <summary>Oscurece, recarga la escena actual y vuelve a aclarar. Si ya está recargando, no hace nada.</summary>
	public async void RecargarEscena(float segundos = 0.5f)
	{
		if (_recargando)
		{
			return;
		}
		_recargando = true;

		await ToSignal(Oscurecer(segundos), Tween.SignalName.Finished);
		GetTree().ReloadCurrentScene();

		// La escena nueva entra al árbol en el fotograma siguiente: se esperan dos para aclarar con todo armado.
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		Aclarar();
		_recargando = false;
	}

	// Un solo tween a la vez: si se pide aclarar a mitad de un oscurecer, sale desde donde estaba.
	private Tween IrA(float alfa, float segundos)
	{
		_tween?.Kill();
		_tween = CreateTween();
		_tween.TweenProperty(_negro, "color:a", alfa, segundos);
		return _tween;
	}
}
