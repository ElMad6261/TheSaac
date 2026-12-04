using Godot;

namespace TheSaac.Player;

/// <summary>
/// Sombra de contacto bajo los pies del jugador: un disco plano generado en tiempo de ejecucion,
/// con el centro algo oscuro y un borde que se desvanece hasta ser transparente. El degradado va
/// por color de vertice (no por textura): un material 3D con una textura PNG de canal alfa no
/// renderizaba el alfa de forma fiable en este proyecto, mientras que el alfa por color de vertice
/// funciona sin problemas. Solo sirve de apoyo visual para que Isaac se vea pisando el suelo; no
/// tiene colision ni afecta la iluminacion de la sala (shading_mode = Unshaded).
/// </summary>
public partial class SombraContacto : MeshInstance3D
{
    // Mas chica que al principio: con el cuerpo estirado 1.4x (ver animaciones-isaac.md) una sombra
    // grande tapaba los pies y el hueco entre las piernas, y de paso el sombreado plano (unshaded,
    // PlayerController.AplicarSombreadoSimple) hace que cualquier mancha oscura se note mucho mas.
    [Export] public float RadioInterno { get; set; } = 0.12f;
    [Export] public float RadioExterno { get; set; } = 0.22f;
    [Export] public float AlfaCentro { get; set; } = 0.4f;
    [Export] public int Segmentos { get; set; } = 20;

    public override void _Ready()
    {
        CastShadow = ShadowCastingSetting.Off;
        Mesh = Construir();
    }

    private Mesh Construir()
    {
        var negro = new Color(0.04f, 0.03f, 0.02f);
        var colorCentro = new Color(negro, AlfaCentro);
        var colorBorde = new Color(negro, 0f);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 Punto(float radio, float angulo) => new Vector3(Mathf.Cos(angulo) * radio, 0f, Mathf.Sin(angulo) * radio);

        for (int i = 0; i < Segmentos; i++)
        {
            float a0 = Mathf.Tau * i / Segmentos;
            float a1 = Mathf.Tau * (i + 1) / Segmentos;
            Vector3 pIn0 = Punto(RadioInterno, a0);
            Vector3 pIn1 = Punto(RadioInterno, a1);
            Vector3 pOut0 = Punto(RadioExterno, a0);
            Vector3 pOut1 = Punto(RadioExterno, a1);

            // Disco central: un triangulo del abanico, color uniforme (sin degradado).
            st.SetColor(colorCentro);
            st.AddVertex(Vector3.Zero);
            st.SetColor(colorCentro);
            st.AddVertex(pIn0);
            st.SetColor(colorCentro);
            st.AddVertex(pIn1);

            // Anillo exterior: del alfa del centro (radio interno) a transparente (radio externo).
            st.SetColor(colorCentro);
            st.AddVertex(pIn0);
            st.SetColor(colorBorde);
            st.AddVertex(pOut0);
            st.SetColor(colorCentro);
            st.AddVertex(pIn1);

            st.SetColor(colorBorde);
            st.AddVertex(pOut0);
            st.SetColor(colorBorde);
            st.AddVertex(pOut1);
            st.SetColor(colorCentro);
            st.AddVertex(pIn1);
        }

        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        st.SetMaterial(mat);
        return st.Commit();
    }
}
