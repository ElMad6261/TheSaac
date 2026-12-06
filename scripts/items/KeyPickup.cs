using Godot;

/// <summary>
/// Llave recogible: Isaac la agarra al tocarla y suma una a GameState.Llaves (el HUD se entera por
/// GameEvents.KeysChanged). Las llaves abren la puerta del tesoro y los cofres con candado.
///
/// Va en la raíz de scenes/items/llave_recogible.tscn: un Area3D en la capa 7 (Recogibles) que solo mira
/// la capa 2 (Jugador), igual que la bomba recogible.
///
/// No tiene modelo propio: usa la llave que ya trae la puerta del tesoro (Puerta_Llave de
/// assets/blend/puerta_tesoro.blend), centrada e inclinada hacia la cámara. Brilla un poco y sube y baja
/// despacio para que se distinga en el piso.
/// </summary>
public partial class KeyPickup : Area3D, IDrop
{
	/// <summary>Cuántas llaves da.</summary>
	[Export] public int Cantidad { get; set; } = 1;

	private const float AlturaCaida = 5.0f;
	private const float SegundosCaida = 0.8f;

	private static Mesh _mallaLlave;   // se saca una vez del .blend de la puerta y se comparte

	private Node3D _giro;
	private bool _cayendo;
	private bool _recogida;
	private float _tiempo;
	private float _alturaBase;

	public override void _Ready()
	{
		_giro = GetNode<Node3D>("Giro");
		MeshInstance3D modelo = GetNode<MeshInstance3D>("Giro/Modelo");
		modelo.Mesh = MallaLlave();
		if (modelo.Mesh != null)
		{
			// La malla viene en su sitio de la puerta: se centra en el nodo.
			modelo.Position = -modelo.Mesh.GetAabb().GetCenter();
		}
		_alturaBase = _giro.Position.Y;
		_tiempo = (float)GD.RandRange(0.0, 6.0);   // que no suban y bajen todas a la vez
		BodyEntered += OnBodyEntered;
	}

	public override void _Process(double delta)
	{
		if (_recogida || _cayendo)
		{
			return;
		}
		_tiempo += (float)delta;
		Vector3 p = _giro.Position;
		p.Y = _alturaBase + Mathf.Sin(_tiempo * 2.5f) * 0.04f;
		_giro.Position = p;
	}

	/// <summary>La malla de la llave (sacada de puerta_tesoro.blend). La usa también la puerta del tesoro para su efecto.</summary>
	public static Mesh MallaLlave()
	{
		if (_mallaLlave != null)
		{
			return _mallaLlave;
		}
		// Se lee la malla del nodo "Puerta_Llave" directamente de los datos de la escena (SceneState), sin
		// instanciar la puerta entera: instanciarla y luego borrarla con Free() daba el error
		// "Attempting to use an uninitialized RID" al armar el piso.
		SceneState escena = GD.Load<PackedScene>("res://assets/blend/puerta_tesoro.blend").GetState();
		for (int nodo = 0; nodo < escena.GetNodeCount(); nodo++)
		{
			if (escena.GetNodeName(nodo) != "Puerta_Llave")
			{
				continue;
			}
			for (int p = 0; p < escena.GetNodePropertyCount(nodo); p++)
			{
				if (escena.GetNodePropertyName(nodo, p) == "mesh")
				{
					_mallaLlave = escena.GetNodePropertyValue(nodo, p).As<Mesh>();
				}
			}
		}
		if (_mallaLlave == null)
		{
			GD.PushWarning("KeyPickup: no se encontró la malla Puerta_Llave en puerta_tesoro.blend.");
		}
		return _mallaLlave;
	}

	/// <summary>Caída del premio (cuando sale de una sala despejada).</summary>
	public void CaerDesdeArriba()
	{
		_cayendo = true;
		_giro.Position += Vector3.Up * AlturaCaida;
		Tween tween = CreateTween();
		tween.TweenProperty(_giro, "position:y", _alturaBase, SegundosCaida)
			.SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
		tween.TweenCallback(Callable.From(TerminarCaida));
	}

	/// <summary>Sale disparada de un cofre: vuela en arco hasta destino (local al padre) y queda ahí.</summary>
	public void SaltarHasta(Vector3 destino, float segundos)
	{
		_cayendo = true;
		Tween tween = CreateTween();
		tween.TweenProperty(this, "position", destino, segundos);
		tween.Parallel().TweenProperty(_giro, "position:y", _alturaBase + 0.8f, segundos / 2)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tween.Chain().TweenProperty(_giro, "position:y", _alturaBase, segundos / 2)
			.SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
		tween.TweenCallback(Callable.From(TerminarCaida));
	}

	private void TerminarCaida()
	{
		_cayendo = false;
		foreach (Node3D cuerpo in GetOverlappingBodies())
		{
			OnBodyEntered(cuerpo);
		}
	}

	private void OnBodyEntered(Node3D cuerpo)
	{
		if (_recogida || _cayendo || !cuerpo.IsInGroup("jugador"))
		{
			return;
		}
		_recogida = true;
		GameState.Instance.AgregarLlaves(Cantidad);

		Tween tween = CreateTween();
		tween.TweenProperty(_giro, "position:y", _giro.Position.Y + 0.5f, 0.15f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tween.Parallel().TweenProperty(_giro, "scale", _giro.Scale * 0.2f, 0.15f);
		tween.TweenCallback(Callable.From(QueueFree));
	}
}
