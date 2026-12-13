using UnityEngine;

public enum FruitSizeTier
{
    Small,
    Medium,
    Large
}

/// <summary>
/// Single source of truth for built-in fruit metadata (model prefix, juice color,
/// leaf-critical support, spawn size range, and audio size tier).
/// </summary>
public static class FruitCatalog
{
    public struct Spec
    {
        public FruitKind kind;
        public string resourcePrefix;
        public Color juiceColor;
        public bool supportsLeafCritical;
        public float minScale;
        public float maxScale;
        public FruitSizeTier sizeTier;
    }

    private static readonly Spec[] Specs =
    {
        new Spec { kind = FruitKind.Watermelon, resourcePrefix = "Watermelon", juiceColor = new Color(0.95f, 0.16f, 0.22f, 1f), supportsLeafCritical = false, minScale = 0.92f, maxScale = 1.24f, sizeTier = FruitSizeTier.Large  },
        new Spec { kind = FruitKind.Apple,      resourcePrefix = "Apple",      juiceColor = new Color(0.92f, 0.24f, 0.18f, 1f), supportsLeafCritical = true,  minScale = 0.84f, maxScale = 1.16f, sizeTier = FruitSizeTier.Medium },
        new Spec { kind = FruitKind.Orange,     resourcePrefix = "Orange",     juiceColor = new Color(1.00f, 0.50f, 0.05f, 1f), supportsLeafCritical = true,  minScale = 0.84f, maxScale = 1.15f, sizeTier = FruitSizeTier.Medium },
        new Spec { kind = FruitKind.Lemon,      resourcePrefix = "Lemon",      juiceColor = new Color(0.98f, 0.88f, 0.14f, 1f), supportsLeafCritical = true,  minScale = 0.78f, maxScale = 1.08f, sizeTier = FruitSizeTier.Small  },
        new Spec { kind = FruitKind.Kiwi,       resourcePrefix = "Kiwi",       juiceColor = new Color(0.45f, 0.82f, 0.14f, 1f), supportsLeafCritical = false, minScale = 0.78f, maxScale = 1.08f, sizeTier = FruitSizeTier.Small  },
        new Spec { kind = FruitKind.Banana,     resourcePrefix = "Banana",     juiceColor = new Color(0.98f, 0.88f, 0.36f, 1f), supportsLeafCritical = false, minScale = 0.86f, maxScale = 1.18f, sizeTier = FruitSizeTier.Medium },
        new Spec { kind = FruitKind.Mango,      resourcePrefix = "Mango",      juiceColor = new Color(1.00f, 0.62f, 0.10f, 1f), supportsLeafCritical = true,  minScale = 0.88f, maxScale = 1.18f, sizeTier = FruitSizeTier.Medium },
        new Spec { kind = FruitKind.Strawberry, resourcePrefix = "Strawberry", juiceColor = new Color(0.94f, 0.16f, 0.24f, 1f), supportsLeafCritical = true,  minScale = 0.74f, maxScale = 1.06f, sizeTier = FruitSizeTier.Small  },
        new Spec { kind = FruitKind.Pineapple,  resourcePrefix = "Pineapple",  juiceColor = new Color(0.98f, 0.82f, 0.16f, 1f), supportsLeafCritical = true,  minScale = 0.90f, maxScale = 1.22f, sizeTier = FruitSizeTier.Large  },
        new Spec { kind = FruitKind.Pear,       resourcePrefix = "Pear",       juiceColor = new Color(0.68f, 0.86f, 0.26f, 1f), supportsLeafCritical = true,  minScale = 0.84f, maxScale = 1.15f, sizeTier = FruitSizeTier.Medium },
    };

    public static FruitKind DetectKindFromName(string objName)
    {
        if (string.IsNullOrEmpty(objName)) return FruitKind.Watermelon;
        string lower = objName.ToLowerInvariant();
        for (int i = 0; i < Specs.Length; i++)
        {
            if (lower.Contains(Specs[i].resourcePrefix.ToLowerInvariant()))
            {
                return Specs[i].kind;
            }
        }
        return FruitKind.Watermelon;
    }

    public static Spec GetSpec(FruitKind kind)
    {
        for (int i = 0; i < Specs.Length; i++)
        {
            if (Specs[i].kind == kind) return Specs[i];
        }
        return Specs[0];
    }
}
