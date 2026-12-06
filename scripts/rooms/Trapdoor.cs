using Godot;

/// <summary>
/// Trampilla al siguiente piso. Va en la sala del jefe (la pone FloorLoader en el centro).
/// Empieza cerrada; cuando la sala del jefe queda despejada (GameEvents.RoomCleared) se abren sus dos
/// tapas, y al pisarla Isaac baja al siguiente piso (FloorLoader.BajarDePiso).
///
/// Va en la raíz de scenes/props/trampilla.tscn, con el modelo de assets/blend/trampilla.blend y un
/// Area3D "Zona" (máscara 2: Jugador) del tamaño del hueco.
/// </summary>
public partial class Trapdoor : Node3D
{
	/// <summary>Segundos que tardan las tapas en abrir.</summary>
	[Export] public float SegundosAbrir { get; set; } = 0.35f;

	public bool Abierta { get; private set; }

	private Room _sala;
	private bool _usada;

	public override void _Ready()
	{
		_sala = FindParentRoom();
		GameEvents.Instance.RoomCleared += OnRoomCleared;
		GetNode<Area3D>("Zona").BodyEntered += OnBodyEntered;

		// Si la sala ya estaba despejada cuando se puso la trampilla, abre de una.
		if (_sala != null && _sala.Despejada)
		{
			Callable.From(Abrir).CallDeferred();
		}
	}

	public override void _ExitTree()
	{
		if (IsInstanceValid(GameEvents.Instance))
		{
			GameEvents.Instance.RoomCleared -= OnRoomCleared;
		}
	}

	private Room FindParentRoom()
	{
		Node n = GetParent();
		while (n != null && n is not Room)
		{
			n = n.GetParent();
		}
		return n as Room;
	}

	private void OnRoomCleared(Room sala)
	{
		if (sala == _sala)
		{
			Abrir();
		}
	}

	/// <summary>Abre las tapas: cada una gira 100° sobre su borde de afuera.</summary>
	public void Abrir()
	{
		if (Abierta)
		{
			return;
		}
		Abierta = true;

		Tween tween = CreateTween().SetParallel();
		AbrirTapa(tween, "Trampilla_Tapa_I", -1f);
		AbrirTapa(tween, "Trampilla_Tapa_D", 1f);

		// Si Isaac ya estaba encima, baja en cuanto terminan de abrir.
		tween.Chain().TweenCallback(Callable.From(() =>
		{
			foreach (Node3D cuerpo in GetNode<Area3D>("Zona").GetOverlappingBodies())
			{
				OnBodyEntered(cuerpo);
			}
		}));
	}

	// La tapa viene del .blend sin bisagra: se le pone un pivote en su borde exterior y se gira ese pivote.
	private void AbrirTapa(Tween tween, string nombre, float lado)
	{
		if (FindChild(nombre, true, false) is not MeshInstance3D tapa)
		{
			return;
		}
		Aabb caja = tapa.GetAabb();
		Vector3 borde = tapa.Transform * new Vector3(lado > 0 ? caja.End.X : caja.Position.X, caja.End.Y, caja.GetCenter().Z);

		Node3D padre = tapa.GetParent<Node3D>();
		Node3D pivote = new Node3D { Name = nombre + "_Bisagra", Position = borde };
		padre.AddChild(pivote);
		Transform3D t = tapa.Transform;
		t.Origin -= borde;
		padre.RemoveChild(tapa);
		pivote.AddChild(tapa);
		tapa.Transform = t;

		tween.TweenProperty(pivote, "rotation_degrees:z", -100f * lado, SegundosAbrir)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private void OnBodyEntered(Node3D cuerpo)
	{
		if (!Abierta || _usada || !cuerpo.IsInGroup("jugador"))
		{
			return;
		}
		_usada = true;
		// Diferido: BodyEntered llega en plena física, y BajarDePiso desactiva a Isaac (eso no se puede ahí).
		if (GetTree().CurrentScene is FloorLoader cargador)
		{
			Callable.From(() => cargador.BajarDePiso(this)).CallDeferred();
		}
	}
}
