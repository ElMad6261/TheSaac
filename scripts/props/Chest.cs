using System.Collections.Generic;
using Godot;

/// <summary>
/// Cofre. Isaac lo abre al tocarlo, como en el original; el de candado (ConLlave) gasta una llave, y si Isaac
/// no tiene, solo se sacude. Al abrir, la tapa gira hacia atrás y salen de 1 a 3 recogibles en arco
/// (sobre todo llaves; a veces bombas). Lo que sale depende de Semilla, así que con la misma semilla de
/// partida el mismo cofre da lo mismo.
///
/// Va en la raíz de scenes/props/cofre.tscn. El modelo está hecho con cajas y las texturas del proyecto
/// (madera, hierro, latón): no hay .blend. Hijos que usa (dentro de "Cuerpo", que es lo que se sacude): "Tapa" (gira sobre su borde de atrás),
/// "Candado" (solo visible si ConLlave), "Herrajes" y "HerrajesOro" (uno u otro según ConLlave) y "Zona"
/// (Area3D que detecta a Isaac, capa 7, máscara 2).
/// </summary>
public partial class Chest : Node3D
{
	/// <summary>True = cofre dorado con candado: hace falta una llave.</summary>
	[Export] public bool ConLlave { get; set; }

	/// <summary>Semilla del contenido. La pone el generador de salas; 0 = al azar.</summary>
	[Export] public uint Semilla { get; set; }

	/// <summary>Cofre del final del juego (sala del jefe del último piso): herrajes dorados, sin candado y
	/// vacío. Al abrirlo solo avisa con la señal Abierto, y FloorLoader muestra la pantalla de fin.</summary>
	[Export] public bool Final { get; set; }

	/// <summary>La tapa se empezó a abrir.</summary>
	[Signal] public delegate void AbiertoEventHandler();

	private static readonly PackedScene Llave = GD.Load<PackedScene>("res://scenes/items/llave_recogible.tscn");
	private static readonly PackedScene Bomba = GD.Load<PackedScene>("res://scenes/items/bomba_recogible.tscn");

	private bool _abierto;
	private bool _sacudiendo;

	public override void _Ready()
	{
		if (Final)
		{
			ConLlave = false;   // el cofre final no pide llave
		}
		bool dorado = ConLlave || Final;
		GetNode<Node3D>("Cuerpo/Candado").Visible = ConLlave;
		GetNode<Node3D>("Cuerpo/Herrajes").Visible = !dorado;
		GetNode<Node3D>("Cuerpo/HerrajesOro").Visible = dorado;
		GetNode<Area3D>("Zona").BodyEntered += OnBodyEntered;
	}

	private void OnBodyEntered(Node3D cuerpo)
	{
		if (_abierto || !cuerpo.IsInGroup("jugador"))
		{
			return;
		}

		if (ConLlave && !GameState.Instance.GastarLlave())
		{
			Sacudir();
			return;
		}

		// Diferido: la señal viene de la física y ahí no se pueden crear áreas nuevas.
		Callable.From(Abrir).CallDeferred();
	}

	private void Abrir()
	{
		if (_abierto)
		{
			return;
		}
		_abierto = true;

		Node3D tapa = GetNode<Node3D>("Cuerpo/Tapa");
		Tween tween = CreateTween();
		tween.TweenProperty(tapa, "rotation_degrees:x", -110f, 0.25f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		if (ConLlave)
		{
			Node3D candado = GetNode<Node3D>("Cuerpo/Candado");
			tween.Parallel().TweenProperty(candado, "scale", Vector3.Zero, 0.2f);
		}

		EmitSignal(SignalName.Abierto);
		if (!Final)
		{
			SoltarContenido();
		}
	}

	private void SoltarContenido()
	{
		Rng rng = new Rng(Semilla != 0 ? Semilla : global::Semilla.Nueva());
		int cantidad = ConLlave ? rng.Range(2, 3) : rng.Range(1, 2);
		Node3D padre = GetParent<Node3D>();

		List<Vector3> usados = new List<Vector3>();
		for (int i = 0; i < cantidad; i++)
		{
			// Sobre todo llaves: 65 % (cofre normal) o 50 % (cofre de candado, que ya costó una).
			bool esLlave = rng.Chance(ConLlave ? 0.5 : 0.65);
			Node3D cosa = (esLlave ? Llave : Bomba).Instantiate<Node3D>();
			padre.AddChild(cosa);
			cosa.Position = Position + Vector3.Up * 0.1f;

			// Destino: en abanico hacia el frente del cofre (hacia la cámara), sin caer encima de otro.
			Vector3 destino = Position;
			for (int intento = 0; intento < 16; intento++)
			{
				// Primero en abanico hacia el frente; si no hay sitio, en cualquier dirección.
				float angulo = Mathf.DegToRad(intento < 8 ? rng.Range(-70, 70) : rng.Range(-180, 180));
				float distancia = 0.7f + (float)rng.NextDouble() * 0.5f;
				destino = Position + new Vector3(Mathf.Sin(angulo), 0, Mathf.Cos(angulo)) * distancia;
				bool libre = HayLugar(padre.ToGlobal(destino));
				foreach (Vector3 u in usados)
				{
					libre &= u.DistanceTo(destino) > 0.45f;
				}
				if (libre)
				{
					break;
				}
			}
			usados.Add(destino);

			if (cosa is KeyPickup llave)
			{
				llave.SaltarHasta(destino, 0.45f);
			}
			else
			{
				// La bomba recogible no tiene su propio salto: se mueve entera en arco.
				Tween t = cosa.CreateTween();
				t.TweenProperty(cosa, "position", destino, 0.45f);
			}
		}
	}

	// True si en ese punto no hay roca, vasija, vacío ni muro (capa 1, Mundo) donde caería el recogible.
	private bool HayLugar(Vector3 punto)
	{
		PhysicsShapeQueryParameters3D consulta = new PhysicsShapeQueryParameters3D
		{
			Shape = new SphereShape3D { Radius = 0.25f },
			Transform = new Transform3D(Basis.Identity, punto + Vector3.Up * 0.3f),
			CollisionMask = 1,
		};
		consulta.Exclude = new Godot.Collections.Array<Rid> { GetNode<StaticBody3D>("Colision").GetRid() };
		return GetWorld3D().DirectSpaceState.IntersectShape(consulta, 1).Count == 0;
	}

	private void Sacudir()
	{
		if (_sacudiendo)
		{
			return;
		}
		_sacudiendo = true;
		Node3D cuerpo = GetNode<Node3D>("Cuerpo");
		Tween tween = CreateTween();
		for (int i = 0; i < 3; i++)
		{
			tween.TweenProperty(cuerpo, "rotation_degrees:z", 6f, 0.05f);
			tween.TweenProperty(cuerpo, "rotation_degrees:z", -6f, 0.05f);
		}
		tween.TweenProperty(cuerpo, "rotation_degrees:z", 0f, 0.05f);
		tween.TweenCallback(Callable.From(() => _sacudiendo = false));
	}
}
