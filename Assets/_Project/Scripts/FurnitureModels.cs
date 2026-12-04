using UnityEngine;

/// <summary>Forma de cada objeto del catálogo.</summary>
public enum FurnitureShape
{
    Sofa,
    Lamp,
    Picture,
    Shelf,
    Plant,
}

/// <summary>
/// Construye la forma visible de cada objeto del catálogo con piezas simples (cubos, cilindros y esferas) dentro de
/// la caja de su tamaño: el sofá con asiento, respaldo, brazos y patas; la lámpara con base, pie y pantalla, etc.
///
/// Las piezas no tienen collider: la física y el agarre usan la caja del objeto. El frente del objeto es +Z
/// (RoomFurniture lo coloca mirando al usuario). Medidas en metros, con el origen en el centro de la caja.
/// </summary>
public static class FurnitureModels
{
    static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int s_ColorId = Shader.PropertyToID("_Color");

    static readonly Color s_DarkWood = new Color(0.25f, 0.16f, 0.1f);
    static readonly Color s_Metal = new Color(0.2f, 0.2f, 0.22f);

    /// <summary>
    /// Crea las piezas bajo <paramref name="parent"/>, que debe estar en metros (sin escala), con el color
    /// principal <paramref name="color"/> y el material <paramref name="material"/>.
    /// </summary>
    public static void Build(FurnitureShape shape, Transform parent, Vector3 size, Color color, Material material)
    {
        var b = -size.y * 0.5f;    // altura de la base
        var t = size.y * 0.5f;     // altura de la parte de arriba
        switch (shape)
        {
            case FurnitureShape.Sofa:
            {
                var legH = 0.1f;
                var baseH = 0.25f;
                var arm = 0.15f;
                var back = 0.2f;
                var light = Color.Lerp(color, Color.white, 0.25f);
                // Patas
                for (var i = 0; i < 4; i++)
                {
                    var x = (i % 2 == 0 ? -1 : 1) * (size.x * 0.5f - 0.08f);
                    var z = (i < 2 ? -1 : 1) * (size.z * 0.5f - 0.08f);
                    Box(parent, material, s_DarkWood, new Vector3(x, b + legH * 0.5f, z), new Vector3(0.06f, legH, 0.06f));
                }
                // Base, respaldo y brazos
                Box(parent, material, color, new Vector3(0f, b + legH + baseH * 0.5f, 0f), new Vector3(size.x, baseH, size.z));
                var backH = size.y - legH - baseH;
                Box(parent, material, color, new Vector3(0f, b + legH + baseH + backH * 0.5f, -size.z * 0.5f + back * 0.5f),
                    new Vector3(size.x, backH, back));
                var armH = backH * 0.45f;
                for (var side = -1; side <= 1; side += 2)
                {
                    Box(parent, material, color, new Vector3(side * (size.x * 0.5f - arm * 0.5f), b + legH + baseH + armH * 0.5f, 0f),
                        new Vector3(arm, armH, size.z));
                }
                // Dos cojines de asiento
                var seatW = (size.x - 2f * arm) * 0.5f - 0.01f;
                var seatD = size.z - back - 0.02f;
                for (var side = -1; side <= 1; side += 2)
                {
                    Box(parent, material, light, new Vector3(side * (seatW * 0.5f + 0.005f), b + legH + baseH + 0.04f, back * 0.5f),
                        new Vector3(seatW, 0.08f, seatD));
                }
                break;
            }

            case FurnitureShape.Lamp:
            {
                var shadeH = size.y * 0.4f;
                var baseH = 0.02f;
                Cylinder(parent, material, s_Metal, new Vector3(0f, b + baseH * 0.5f, 0f), size.x * 0.8f, baseH);
                var poleH = size.y - shadeH - baseH + 0.02f;
                Cylinder(parent, material, s_Metal, new Vector3(0f, b + baseH + poleH * 0.5f, 0f), 0.02f, poleH);
                // Pantalla: un cilindro ancho y una tapa algo más estrecha arriba, para que parezca cónica.
                Cylinder(parent, material, color, new Vector3(0f, t - shadeH * 0.6f, 0f), size.x, shadeH * 0.8f);
                Cylinder(parent, material, color, new Vector3(0f, t - shadeH * 0.1f, 0f), size.x * 0.8f, shadeH * 0.2f);
                break;
            }

            case FurnitureShape.Picture:
            {
                var frame = 0.04f;
                // Marco (detrás) y lienzo con un paisaje sencillo (delante, +Z).
                Box(parent, material, s_DarkWood, Vector3.zero, size);
                var w = size.x - 2f * frame;
                var h = size.y - 2f * frame;
                var front = size.z * 0.5f + 0.002f;
                Box(parent, material, new Color(0.55f, 0.75f, 0.95f), new Vector3(0f, h * 0.2f, front), new Vector3(w, h * 0.6f, 0.004f));
                Box(parent, material, color, new Vector3(0f, -h * 0.3f, front), new Vector3(w, h * 0.4f, 0.004f));
                Sphere(parent, material, new Color(1f, 0.85f, 0.3f), new Vector3(w * 0.25f, h * 0.3f, front + 0.002f),
                    new Vector3(h * 0.22f, h * 0.22f, 0.004f));
                break;
            }

            case FurnitureShape.Shelf:
            {
                var board = 0.03f;
                // Tabla arriba (su cara superior es la de la caja, para apoyar cosas) y dos escuadras debajo, contra la pared (-Z).
                Box(parent, material, color, new Vector3(0f, t - board * 0.5f, 0f), new Vector3(size.x, board, size.z));
                var bracketH = size.y - board;
                for (var side = -1; side <= 1; side += 2)
                {
                    var x = side * size.x * 0.35f;
                    Box(parent, material, s_Metal, new Vector3(x, b + bracketH * 0.5f, -size.z * 0.5f + 0.01f),
                        new Vector3(0.02f, bracketH, 0.02f));
                    Box(parent, material, s_Metal, new Vector3(x, t - board - 0.01f, 0f), new Vector3(0.02f, 0.02f, size.z * 0.9f));
                }
                break;
            }

            case FurnitureShape.Plant:
            {
                var potH = size.y * 0.35f;
                var potD = size.x * 0.7f;
                Cylinder(parent, material, new Color(0.75f, 0.4f, 0.25f), new Vector3(0f, b + potH * 0.5f, 0f), potD, potH);
                Cylinder(parent, material, new Color(0.3f, 0.2f, 0.12f), new Vector3(0f, b + potH + 0.005f, 0f), potD * 0.9f, 0.01f);
                // Hojas: varias esferas verdes a distintas alturas.
                var leafY = b + potH;
                var foliage = size.y - potH;
                var dark = Color.Lerp(color, Color.black, 0.25f);
                Sphere(parent, material, color, new Vector3(0f, leafY + foliage * 0.55f, 0f), Vector3.one * size.x * 0.75f);
                Sphere(parent, material, dark, new Vector3(-size.x * 0.22f, leafY + foliage * 0.35f, 0.02f), Vector3.one * size.x * 0.5f);
                Sphere(parent, material, dark, new Vector3(size.x * 0.22f, leafY + foliage * 0.4f, -0.02f), Vector3.one * size.x * 0.5f);
                Sphere(parent, material, color, new Vector3(0.02f, t - size.x * 0.25f, 0f), Vector3.one * size.x * 0.45f);
                break;
            }
        }
    }

    static void Box(Transform parent, Material material, Color color, Vector3 position, Vector3 size)
        => Part(PrimitiveType.Cube, parent, material, color, position, size);

    // El cilindro de Unity mide 2 de alto y 1 de diámetro.
    static void Cylinder(Transform parent, Material material, Color color, Vector3 position, float diameter, float height)
        => Part(PrimitiveType.Cylinder, parent, material, color, position, new Vector3(diameter, height * 0.5f, diameter));

    static void Sphere(Transform parent, Material material, Color color, Vector3 position, Vector3 size)
        => Part(PrimitiveType.Sphere, parent, material, color, position, size);

    static void Part(PrimitiveType type, Transform parent, Material material, Color color, Vector3 position, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        // Sin collider (al instante: si no, durante un frame formaría parte del cuerpo físico del mueble).
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = type.ToString();
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;

        var renderer = go.GetComponent<Renderer>();
        if (material != null)
            renderer.sharedMaterial = material;
        var block = new MaterialPropertyBlock();
        block.SetColor(s_BaseColorId, color);
        block.SetColor(s_ColorId, color);
        renderer.SetPropertyBlock(block);
    }
}
