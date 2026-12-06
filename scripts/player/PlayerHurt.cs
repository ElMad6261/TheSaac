using Godot;

/// <summary>
/// Lo que le pasa a Isaac cuando pierde vida. Va en scenes/player/jugador.tscn → Herido, junto a "Vida"
/// (HealthComponent), que es quien lleva la cuenta y la invulnerabilidad. Aquí solo va lo propio del jugador:
/// - Al recibir el golpe entra en la pose de daño (PlayerController.MostrarHerido) y se pone rojo un instante.
/// - Cuando termina la pose y mientras siga invulnerable, el modelo parpadea.
/// - Si la vida llega a cero, Isaac se queda quieto y aparece la pantalla "MORISTE" (PantallaFin) encima del
///   nivel. Con E empieza una partida nueva (Basement 1, semilla nueva, sin llaves, bombas iniciales).
/// </summary>
public partial class PlayerHurt : Node
{
	/// <summary>Segundos que dura la pose de daño (y el destello rojo). Debe ser menor que la invulnerabilidad.</summary>
	[Export] public float SegundosPose { get; set; } = 0.45f;

	/// <summary>Veces por segundo que el modelo aparece y desaparece mientras Isaac es invulnerable.</summary>
	[Export] public float ParpadeosPorSegundo { get; set; } = 10.0f;

	private HealthComponent _vida;
	private PlayerController _control;
	private Node3D _modelo;
	private StandardMaterial3D _rojo;   // capa roja encima del modelo: su transparencia hace el destello
	private double _pose;               // segundos que le quedan a la pose de daño
	private double _reloj;
	private bool _muerto;               // para no abrir la pantalla de muerte dos veces

	public override void _Ready()
	{
		_vida = GetNode<HealthComponent>("../Vida");
		_control = GetParent<PlayerController>();
		_modelo = GetNode<Node3D>("../Modelo");
		_vida.Herido += OnHerido;
		_vida.Murio += OnMurio;

		// Capa roja: un material que se dibuja encima de cada malla de Isaac (MaterialOverlay). Arranca invisible.
		_rojo = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1.0f, 0.15f, 0.1f, 0.0f),
		};
		foreach (Node nodo in _modelo.FindChildren("*", "MeshInstance3D", true, false))
		{
			((MeshInstance3D)nodo).MaterialOverlay = _rojo;
		}
	}

	public override void _Process(double delta)
	{
		// 1) Pose de daño: visible, con el rojo apagándose.
		if (_pose > 0)
		{
			_pose -= delta;
			float resto = Mathf.Clamp((float)_pose / SegundosPose, 0, 1);   // 1 = recién golpeado, 0 = termina la pose
			_rojo.AlbedoColor = new Color(1.0f, 0.15f, 0.1f, 0.6f * resto);
			_modelo.Visible = true;
			return;
		}

		// 2) Sin invulnerabilidad: normal.
		if (!_vida.Invulnerable)
		{
			_modelo.Visible = true;
			return;
		}

		// 3) Resto de la invulnerabilidad: parpadea (visible en la primera mitad de cada parpadeo).
		_reloj += delta;
		_modelo.Visible = (_reloj * ParpadeosPorSegundo) % 1.0 < 0.5;
	}

	private void OnHerido(int cantidad)
	{
		_pose = SegundosPose;
		_reloj = 0;
		_control.MostrarHerido(SegundosPose);
	}

	private async void OnMurio()
	{
		if (_muerto)
		{
			return;
		}
		_muerto = true;

		// Isaac deja de moverse (y de recibir golpes). Se espera un momento para que se vea la pose de daño.
		Node escena = GetTree().CurrentScene;
		// Diferido: el golpe puede llegar en plena física (pinchos, explosión), y ahí no se desactiva un cuerpo.
		_control.SetDeferred(Node.PropertyName.ProcessMode, (int)ProcessModeEnum.Disabled);
		await ToSignal(GetTree().CreateTimer(0.6f), SceneTreeTimer.SignalName.Timeout);

		// Pantalla de muerte encima del nivel congelado (el fondo es semitransparente).
		// Como en Isaac, morir termina la partida: con E se empieza de nuevo desde Basement 1 (PantallaFin
		// llama a GameState.NewRun), así no se pueden juntar llaves muriendo a propósito.
		uint semilla = GameState.Instance.SemillaPartida;
		escena.AddChild(new PantallaFin
		{
			Titulo = "MORISTE",
			ColorTitulo = new Color(0.9f, 0.2f, 0.15f),
			Detalle = semilla != 0 ? $"SEMILLA {Semilla.ACodigo(semilla)}" : "",
			Pie = "PULSA ENTER PARA REINICIAR",
			OpacidadFondo = 0.75f,
			SegundosAparecer = 0.5f,
		});
	}
}
