using UnityEngine;

/// <summary>Drinks customers can order. The colour is what the glass has to end up as (one bottle or a mix of two).</summary>
public static class BartenderDrinkMenu
{
    public readonly struct Recipe
    {
        public readonly string name;
        public readonly string howTo;     // hint shown to the player
        public readonly Color color;
        public readonly float fill;       // 0..1 of the glass
        public readonly int unlockedAtLevel;

        public Recipe(string name, string howTo, Color color, float fill, int unlockedAtLevel)
        {
            this.name = name; this.howTo = howTo; this.color = color; this.fill = fill; this.unlockedAtLevel = unlockedAtLevel;
        }
    }

    // Liquid colours of the bottles on the counter (the station builder uses the same values).
    public static readonly Color SojuColor = new Color(0.78f, 0.90f, 1.00f);
    public static readonly Color RedWineColor = new Color(0.45f, 0.04f, 0.12f);
    public static readonly Color WhiteWineColor = new Color(0.93f, 0.85f, 0.40f);
    public static readonly Color OrangeSodaColor = new Color(0.97f, 0.52f, 0.10f);
    public static readonly Color BeerColor = new Color(0.80f, 0.55f, 0.18f);

    public const float ColorTolerance = 0.22f;

    public static readonly Recipe[] All =
    {
        new Recipe("Soju",        "dispensador Soju",          SojuColor,          0.30f, 0),
        new Recipe("Vino tinto",  "dispensador Vino tinto",    RedWineColor,       0.55f, 0),
        new Recipe("Refresco",    "dispensador Refresco",      OrangeSodaColor,    0.60f, 0),
        new Recipe("Vino blanco", "dispensador Vino blanco",   WhiteWineColor,     0.55f, 1),
        new Recipe("Cerveza", "abre el refrigerador y entrega una botella", BeerColor, 0.70f, 1),
        new Recipe("Sangría",     "mitad Vino tinto + mitad Refresco; mezcla con la cuchara", Color.Lerp(RedWineColor, OrangeSodaColor, 0.5f), 0.70f, 2),
    };

    public static Recipe Pick(int levelIndex)
    {
        int count = 0;
        foreach (var r in All) if (r.unlockedAtLevel <= levelIndex) count++;
        int pick = Random.Range(0, count);
        foreach (var r in All)
        {
            if (r.unlockedAtLevel > levelIndex) continue;
            if (pick-- == 0) return r;
        }
        return All[0];
    }

    public static float ColorDistance(Color a, Color b)
    {
        float dr = a.r - b.r, dg = a.g - b.g, db = a.b - b.b;
        return Mathf.Sqrt(dr * dr + dg * dg + db * db);
    }

    public static bool Matches(Color glass, Color wanted) => ColorDistance(glass, wanted) <= ColorTolerance;
}
