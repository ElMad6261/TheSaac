using Godot;

/// <summary>
/// HUD de Isaac: los corazones y el contador de bombas, arriba a la izquierda.
/// Va en la raíz de scenes/ui/hud.tscn (un CanvasLayer), que está dentro de jugador.tscn.
/// - Corazones: lee la vida del nodo "Vida" de Isaac (HealthComponent) y escucha su señal VidaCambio.
///   Cada corazón son dos medios: lleno, medio o vacío.
/// - Bombas: lee GameState.Bombas y escucha GameEvents.BombsChanged.
/// El arte (assets/ui/, de tools/godot/generar_arte_bomba.py) se escala por un entero con filtro Nearest,
/// igual que el globo del aviso de interacción.
/// </summary>
public partial class Hud : CanvasLayer
{
	[Export] public Texture2D CorazonLleno { get; set; }
	[Export] public Texture2D CorazonMedio { get; set; }
	[Export] public Texture2D CorazonVacio { get; set; }

	private HBoxContainer _corazones;
	private Label _bombas;
	private Label _llaves;
	private Label _infoPiso;
	private Label _titulo;
	private Tween _tweenTitulo;

	public override void _Ready()
	{
		_corazones = GetNode<HBoxContainer>("Raiz/Columna/Corazones");
		_bombas = GetNode<Label>("Raiz/Columna/Bombas/Texto");

		HealthComponent vida = GetParent().GetNodeOrNull<HealthComponent>("Vida");
		if (vida != null)
		{
			vida.VidaCambio += MostrarVida;
			// La vida se fija en el _Ready de HealthComponent, que puede correr después de este: se lee un fotograma más tarde.
			Callable.From(() => MostrarVida(vida.Vida, vida.VidaMaxima)).CallDeferred();
		}

		GameEvents.Instance.BombsChanged += MostrarBombas;
		MostrarBombas(GameState.Instance.Bombas);

		// Llaves y datos del piso (solo en los pisos generados: en los demás niveles el texto queda vacío).
		_llaves = GetNodeOrNull<Label>("Raiz/Columna/Llaves/Texto");
		_infoPiso = GetNodeOrNull<Label>("InfoPiso");
		_titulo = GetNodeOrNull<Label>("Titulo");
		GameEvents.Instance.KeysChanged += MostrarLlaves;
		GameEvents.Instance.PisoEmpezado += MostrarPiso;
		MostrarLlaves(GameState.Instance.Llaves);
	}

	public override void _ExitTree()
	{
		// GameEvents vive toda la partida y este HUD no: al salir (por ejemplo, al recargar el nivel) hay que soltarse.
		// (Al cerrar el juego GameEvents puede haberse borrado antes: por eso se comprueba.)
		if (IsInstanceValid(GameEvents.Instance))
		{
			GameEvents.Instance.BombsChanged -= MostrarBombas;
			GameEvents.Instance.KeysChanged -= MostrarLlaves;
			GameEvents.Instance.PisoEmpezado -= MostrarPiso;
		}
	}

	/// <summary>Dibuja un corazón por cada dos medios de vida máxima: lleno, medio o vacío según la vida actual.</summary>
	private void MostrarVida(int vida, int vidaMaxima)
	{
		foreach (Node viejo in _corazones.GetChildren())
		{
			viejo.QueueFree();
		}

		for (int medios = 0; medios < vidaMaxima; medios += 2)
		{
			int quedan = vida - medios;   // medios corazones que le tocan a este corazón
			_corazones.AddChild(new TextureRect
			{
				Texture = quedan >= 2 ? CorazonLleno : (quedan == 1 ? CorazonMedio : CorazonVacio),
				MouseFilter = Control.MouseFilterEnum.Ignore,
			});
		}
	}

	private void MostrarBombas(int bombas)
	{
		_bombas.Text = bombas.ToString("00");   // siempre dos cifras: 01, 02... como en Isaac
	}

	private void MostrarLlaves(int llaves)
	{
		if (_llaves != null)
		{
			_llaves.Text = llaves.ToString("00");
		}
	}

	/// <summary>Al empezar un piso: abajo a la izquierda el piso y la semilla; en el centro, el nombre del piso
	/// un par de segundos (como el cartel de Isaac al bajar).</summary>
	private void MostrarPiso(string nombre, string codigoSemilla)
	{
		if (_infoPiso != null)
		{
			_infoPiso.Text = $"{nombre}   SEMILLA {codigoSemilla}";
		}
		if (_titulo == null)
		{
			return;
		}
		_titulo.Text = nombre;
		_titulo.Modulate = Colors.White;
		_tweenTitulo?.Kill();
		_tweenTitulo = CreateTween();
		// Un poco más largo que antes: el cartel sale con la pantalla todavía en negro (Fundido).
		_tweenTitulo.TweenInterval(2.2f);
		_tweenTitulo.TweenProperty(_titulo, "modulate:a", 0f, 0.6f);
	}
}
