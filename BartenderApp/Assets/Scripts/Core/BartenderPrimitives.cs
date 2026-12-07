using UnityEngine;

/// <summary>
/// GameObject.CreatePrimitive for URP. In a player build CreatePrimitive gives the mesh the Built-in pipeline's
/// Default-Material, which URP cannot draw (bright magenta); in the Editor it looked fine. This swaps in a URP Lit
/// material so tap handles, spoons, fridge doors and the rest render the same on phones and the web.
/// </summary>
public static class BartenderPrimitives
{
    static Material lit;

    public static GameObject Create(PrimitiveType type)
    {
        var go = GameObject.CreatePrimitive(type);
        var renderer = go.GetComponent<Renderer>();
        var material = Lit;
        if (renderer != null && material != null) renderer.sharedMaterial = material;   // .material later clones it
        return go;
    }

    public static Material Lit
    {
        get
        {
            if (lit != null) return lit;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) return null;
            lit = new Material(shader) { name = "Primitiva URP", color = new Color(0.8f, 0.8f, 0.8f) };
            return lit;
        }
    }
}
