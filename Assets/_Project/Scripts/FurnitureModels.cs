using System.Collections.Generic;
using UnityEngine;

/// <summary>Forma de cada objeto del catálogo.</summary>
public enum FurnitureShape
{
    Sofa,
    Lamp,
    Picture,
    Shelf,
    Plant,
    Chair,
    Bed,
    Hoop,
    Ball,
    Dartboard,
    Dart,
}

/// <summary>Pieza que lleva el color principal del objeto (se recolorea al cambiar el color desde el menú).</summary>
public struct TintedPart
{
    public Renderer Renderer;
    public float Shade;   // 0 = color principal; positivo = más claro; negativo = más oscuro
}

/// <summary>
/// Construye la forma visible de cada objeto del catálogo con piezas simples (cubos, cilindros y esferas) dentro de
/// la caja de su tamaño: el sofá con asiento, respaldo, brazos y patas; la lámpara con base, pie y pantalla, etc.
///
/// Las piezas no tienen collider: la física y el agarre usan la caja del objeto. El frente del objeto es +Z
/// (RoomFurniture lo coloca mirando al usuario). Medidas en metros, con el origen en el centro de la caja.
///
/// Las piezas del color principal (tapicería, pantalla, tabla...) se devuelven para poder cambiarles el color y el
/// acabado desde el menú; las demás (patas, marco, maceta...) mantienen el suyo.
/// </summary>
public static class FurnitureModels
{
    /// <summary>Acabados que se pueden elegir desde el menú.</summary>
    public static readonly string[] FinishNames = { "Mate", "Brillante", "Metálico" };
    static readonly float[] s_FinishSmoothness = { 0.15f, 0.75f, 0.55f };
    static readonly float[] s_FinishMetallic = { 0f, 0f, 0.85f };

    static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int s_ColorId = Shader.PropertyToID("_Color");
    static readonly int s_SmoothnessId = Shader.PropertyToID("_Smoothness");
    static readonly int s_GlossinessId = Shader.PropertyToID("_Glossiness");
    static readonly int s_MetallicId = Shader.PropertyToID("_Metallic");

    static readonly Color s_DarkWood = new Color(0.25f, 0.16f, 0.1f);
    static readonly Color s_Metal = new Color(0.2f, 0.2f, 0.22f);

    static Material s_Material;
    static PhysicsMaterial s_BallPhysics;

    /// <summary>Diámetro de la pelota y del aro (por dentro cabe la pelota con holgura).</summary>
    public const float BallDiameter = 0.2f;
    const float k_RimRadius = 0.17f;

    /// <summary>
    /// Objetos con colliders propios (la canasta: tablero y aro, para que la pelota pueda pasar por dentro; la pelota:
    /// una esfera que bota). En ellos la caja del objeto solo sirve para cogerlo con la mano (es trigger).
    /// </summary>
    public static bool HasOwnColliders(FurnitureShape shape) =>
        shape == FurnitureShape.Hoop || shape == FurnitureShape.Ball || shape == FurnitureShape.Dart;

    // Color de una pieza: o derivado del principal (con un tono más claro/oscuro) o fijo.
    struct Paint
    {
        public bool Main;
        public float Shade;
        public Color Fixed;

        public static Paint Of(Color color) => new Paint { Fixed = color };
        public static Paint MainColor(float shade = 0f) => new Paint { Main = true, Shade = shade };
    }

    /// <summary>
    /// Material compartido de todas las piezas (URP Lit: admite color, brillo y metal por pieza). La oclusión con
    /// objetos reales la hace la malla de la habitación (OcclusionController), así que no hace falta un shader especial.
    /// </summary>
    public static Material SharedMaterial
    {
        get
        {
            if (s_Material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                s_Material = new Material(shader != null ? shader : Shader.Find("Standard")) { name = "RA Room Muebles" };
            }
            return s_Material;
        }
    }

    /// <summary>
    /// Crea las piezas bajo <paramref name="parent"/>, que debe estar en metros (sin escala), con el color
    /// principal <paramref name="color"/>. Devuelve las piezas del color principal.
    /// </summary>
    public static List<TintedPart> Build(FurnitureShape shape, Transform parent, Vector3 size, Color color)
    {
        var tinted = new List<TintedPart>();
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
                // Patas
                for (var i = 0; i < 4; i++)
                {
                    var x = (i % 2 == 0 ? -1 : 1) * (size.x * 0.5f - 0.08f);
                    var z = (i < 2 ? -1 : 1) * (size.z * 0.5f - 0.08f);
                    Box(parent, tinted, Paint.Of(s_DarkWood), new Vector3(x, b + legH * 0.5f, z), new Vector3(0.06f, legH, 0.06f));
                }
                // Base, respaldo y brazos
                Box(parent, tinted, Paint.MainColor(), new Vector3(0f, b + legH + baseH * 0.5f, 0f), new Vector3(size.x, baseH, size.z));
                var backH = size.y - legH - baseH;
                Box(parent, tinted, Paint.MainColor(), new Vector3(0f, b + legH + baseH + backH * 0.5f, -size.z * 0.5f + back * 0.5f),
                    new Vector3(size.x, backH, back));
                var armH = backH * 0.45f;
                for (var side = -1; side <= 1; side += 2)
                {
                    Box(parent, tinted, Paint.MainColor(), new Vector3(side * (size.x * 0.5f - arm * 0.5f), b + legH + baseH + armH * 0.5f, 0f),
                        new Vector3(arm, armH, size.z));
                }
                // Dos cojines de asiento, un poco más claros
                var seatW = (size.x - 2f * arm) * 0.5f - 0.01f;
                var seatD = size.z - back - 0.02f;
                for (var side = -1; side <= 1; side += 2)
                {
                    Box(parent, tinted, Paint.MainColor(0.25f), new Vector3(side * (seatW * 0.5f + 0.005f), b + legH + baseH + 0.04f, back * 0.5f),
                        new Vector3(seatW, 0.08f, seatD));
                }
                break;
            }

            case FurnitureShape.Lamp:
            {
                var shadeH = size.y * 0.4f;
                var baseH = 0.02f;
                Cylinder(parent, tinted, Paint.Of(s_Metal), new Vector3(0f, b + baseH * 0.5f, 0f), size.x * 0.8f, baseH);
                var poleH = size.y - shadeH - baseH + 0.02f;
                Cylinder(parent, tinted, Paint.Of(s_Metal), new Vector3(0f, b + baseH + poleH * 0.5f, 0f), 0.02f, poleH);
                // Pantalla: un cilindro ancho y una tapa algo más estrecha arriba, para que parezca cónica.
                Cylinder(parent, tinted, Paint.MainColor(), new Vector3(0f, t - shadeH * 0.6f, 0f), size.x, shadeH * 0.8f);
                Cylinder(parent, tinted, Paint.MainColor(), new Vector3(0f, t - shadeH * 0.1f, 0f), size.x * 0.8f, shadeH * 0.2f);
                break;
            }

            case FurnitureShape.Picture:
            {
                var frame = 0.04f;
                // Marco (color principal) y lienzo con un paisaje sencillo (delante, +Z).
                Box(parent, tinted, Paint.MainColor(), Vector3.zero, size);
                var w = size.x - 2f * frame;
                var h = size.y - 2f * frame;
                var front = size.z * 0.5f + 0.002f;
                Box(parent, tinted, Paint.Of(new Color(0.55f, 0.75f, 0.95f)), new Vector3(0f, h * 0.2f, front), new Vector3(w, h * 0.6f, 0.004f));
                Box(parent, tinted, Paint.Of(new Color(0.35f, 0.65f, 0.35f)), new Vector3(0f, -h * 0.3f, front), new Vector3(w, h * 0.4f, 0.004f));
                Sphere(parent, tinted, Paint.Of(new Color(1f, 0.85f, 0.3f)), new Vector3(w * 0.25f, h * 0.3f, front + 0.002f),
                    new Vector3(h * 0.22f, h * 0.22f, 0.004f));
                break;
            }

            case FurnitureShape.Shelf:
            {
                var board = 0.03f;
                // Tabla arriba (su cara superior es la de la caja, para apoyar cosas) y dos escuadras debajo, contra la pared (-Z).
                Box(parent, tinted, Paint.MainColor(), new Vector3(0f, t - board * 0.5f, 0f), new Vector3(size.x, board, size.z));
                var bracketH = size.y - board;
                for (var side = -1; side <= 1; side += 2)
                {
                    var x = side * size.x * 0.35f;
                    Box(parent, tinted, Paint.Of(s_Metal), new Vector3(x, b + bracketH * 0.5f, -size.z * 0.5f + 0.01f),
                        new Vector3(0.02f, bracketH, 0.02f));
                    Box(parent, tinted, Paint.Of(s_Metal), new Vector3(x, t - board - 0.01f, 0f), new Vector3(0.02f, 0.02f, size.z * 0.9f));
                }
                break;
            }

            case FurnitureShape.Plant:
            {
                var potH = size.y * 0.35f;
                var potD = size.x * 0.7f;
                // Maceta (color principal) y tierra.
                Cylinder(parent, tinted, Paint.MainColor(), new Vector3(0f, b + potH * 0.5f, 0f), potD, potH);
                Cylinder(parent, tinted, Paint.Of(new Color(0.3f, 0.2f, 0.12f)), new Vector3(0f, b + potH + 0.005f, 0f), potD * 0.9f, 0.01f);
                // Hojas: varias esferas verdes a distintas alturas.
                var leafY = b + potH;
                var foliage = size.y - potH;
                var green = new Color(0.3f, 0.65f, 0.3f);
                var darkGreen = new Color(0.22f, 0.5f, 0.22f);
                Sphere(parent, tinted, Paint.Of(green), new Vector3(0f, leafY + foliage * 0.55f, 0f), Vector3.one * size.x * 0.75f);
                Sphere(parent, tinted, Paint.Of(darkGreen), new Vector3(-size.x * 0.22f, leafY + foliage * 0.35f, 0.02f), Vector3.one * size.x * 0.5f);
                Sphere(parent, tinted, Paint.Of(darkGreen), new Vector3(size.x * 0.22f, leafY + foliage * 0.4f, -0.02f), Vector3.one * size.x * 0.5f);
                Sphere(parent, tinted, Paint.Of(green), new Vector3(0.02f, t - size.x * 0.25f, 0f), Vector3.one * size.x * 0.45f);
                break;
            }

            case FurnitureShape.Chair:
            {
                var seatY = b + 0.45f;
                var seat = 0.05f;
                var leg = 0.04f;
                // Patas
                for (var i = 0; i < 4; i++)
                {
                    var x = (i % 2 == 0 ? -1 : 1) * (size.x * 0.5f - leg);
                    var z = (i < 2 ? -1 : 1) * (size.z * 0.5f - leg);
                    Box(parent, tinted, Paint.Of(s_DarkWood), new Vector3(x, b + (seatY - b) * 0.5f, z), new Vector3(leg, seatY - b, leg));
                }
                // Asiento y respaldo (detrás, -Z) con sus dos postes
                Box(parent, tinted, Paint.MainColor(), new Vector3(0f, seatY + seat * 0.5f, 0f), new Vector3(size.x, seat, size.z));
                var backZ = -size.z * 0.5f + leg * 0.5f;
                var postH = t - seatY - seat;
                for (var side = -1; side <= 1; side += 2)
                {
                    Box(parent, tinted, Paint.Of(s_DarkWood), new Vector3(side * (size.x * 0.5f - leg), seatY + seat + postH * 0.5f, backZ),
                        new Vector3(leg, postH, leg));
                }
                Box(parent, tinted, Paint.MainColor(), new Vector3(0f, t - postH * 0.3f, backZ), new Vector3(size.x - 2f * leg, postH * 0.5f, 0.03f));
                break;
            }

            case FurnitureShape.Bed:
            {
                var legH = 0.08f;
                var frameH = 0.22f;
                var mattressH = 0.18f;
                var head = 0.06f;
                for (var i = 0; i < 4; i++)
                {
                    var x = (i % 2 == 0 ? -1 : 1) * (size.x * 0.5f - 0.06f);
                    var z = (i < 2 ? -1 : 1) * (size.z * 0.5f - 0.06f);
                    Box(parent, tinted, Paint.Of(s_DarkWood), new Vector3(x, b + legH * 0.5f, z), new Vector3(0.06f, legH, 0.06f));
                }
                // Estructura y cabecero (detrás, -Z), un poco más oscuros que el color principal
                Box(parent, tinted, Paint.MainColor(-0.2f), new Vector3(0f, b + legH + frameH * 0.5f, 0f), new Vector3(size.x, frameH, size.z));
                Box(parent, tinted, Paint.MainColor(-0.2f), new Vector3(0f, 0f, -size.z * 0.5f + head * 0.5f), new Vector3(size.x, size.y, head));
                // Colchón, almohada y manta (más clara) sobre los pies
                var mattressY = b + legH + frameH;
                var mattressD = size.z - head - 0.02f;
                var mattressZ = head * 0.5f + 0.01f;
                Box(parent, tinted, Paint.Of(new Color(0.95f, 0.95f, 0.92f)), new Vector3(0f, mattressY + mattressH * 0.5f, mattressZ),
                    new Vector3(size.x - 0.04f, mattressH, mattressD));
                Box(parent, tinted, Paint.Of(Color.white), new Vector3(0f, mattressY + mattressH + 0.05f, -size.z * 0.5f + head + 0.22f),
                    new Vector3(size.x * 0.7f, 0.1f, 0.3f));
                var blanketD = mattressD * 0.6f;
                Box(parent, tinted, Paint.MainColor(0.3f), new Vector3(0f, mattressY + mattressH * 0.5f + 0.01f, size.z * 0.5f - blanketD * 0.5f),
                    new Vector3(size.x - 0.02f, mattressH + 0.03f, blanketD));
                break;
            }

            case FurnitureShape.Hoop:
            {
                // Tablero contra la pared (-Z), aro delante con su red. Tablero, soporte y aro tienen collider propio
                // (el aro, en segmentos), para que la pelota rebote en ellos y pase por dentro del aro.
                var board = 0.02f;
                var boardBottom = b + 0.17f;
                var boardH = t - boardBottom;
                var boardZ = -size.z * 0.5f + board * 0.5f;
                var boardCenter = new Vector3(0f, boardBottom + boardH * 0.5f, boardZ);
                var boardSize = new Vector3(size.x, boardH, board);
                Box(parent, tinted, Paint.Of(new Color(0.95f, 0.95f, 0.95f)), boardCenter, boardSize);
                AddCollider(parent, boardCenter, boardSize, Quaternion.identity);
                // Cuadro pintado en el tablero, encima del aro
                var front = boardZ + board * 0.5f + 0.002f;
                var squareW = size.x * 0.4f;
                var squareH = boardH * 0.45f;
                var squareY = boardBottom + 0.04f + squareH * 0.5f;
                var line = 0.015f;
                Box(parent, tinted, Paint.MainColor(), new Vector3(0f, squareY + squareH * 0.5f, front), new Vector3(squareW, line, 0.003f));
                Box(parent, tinted, Paint.MainColor(), new Vector3(-squareW * 0.5f, squareY, front), new Vector3(line, squareH, 0.003f));
                Box(parent, tinted, Paint.MainColor(), new Vector3(squareW * 0.5f, squareY, front), new Vector3(line, squareH, 0.003f));

                // Aro
                var rimY = b + 0.2f;
                var bracket = 0.06f;
                var rimCenter = new Vector3(0f, rimY, boardZ + board * 0.5f + bracket + k_RimRadius);
                var bracketCenter = new Vector3(0f, rimY, boardZ + board * 0.5f + bracket * 0.5f);
                Box(parent, tinted, Paint.Of(s_Metal), bracketCenter, new Vector3(0.08f, 0.02f, bracket));
                AddCollider(parent, bracketCenter, new Vector3(0.08f, 0.02f, bracket), Quaternion.identity);
                const int segments = 16;
                var segmentLength = 2f * Mathf.PI * k_RimRadius / segments * 1.08f;
                for (var i = 0; i < segments; i++)
                {
                    var angle = 360f * i / segments;
                    var rad = angle * Mathf.Deg2Rad;
                    var position = rimCenter + new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * k_RimRadius;
                    var rotation = Quaternion.Euler(0f, angle + 90f, 0f);
                    var segment = new Vector3(0.016f, 0.016f, segmentLength);
                    Box(parent, tinted, Paint.MainColor(), position, segment).localRotation = rotation;
                    AddCollider(parent, position, segment, rotation);
                }
                // Red: cuerdas blancas que bajan del aro y se cierran un poco (sin collider: la pelota la atraviesa).
                var netH = rimY - b - 0.02f;
                for (var i = 0; i < 12; i++)
                {
                    var angle = 360f * i / 12;
                    var rad = angle * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                    var topPoint = rimCenter + dir * k_RimRadius;
                    var bottomPoint = rimCenter + dir * (k_RimRadius * 0.65f) + Vector3.down * netH;
                    var cord = Box(parent, tinted, Paint.Of(Color.white), (topPoint + bottomPoint) * 0.5f,
                        new Vector3(0.005f, 0.005f, (topPoint - bottomPoint).magnitude));
                    cord.localRotation = Quaternion.LookRotation(topPoint - bottomPoint);
                }
                Ring(parent, tinted, rimCenter + Vector3.down * netH * 0.5f, k_RimRadius * 0.83f);
                Ring(parent, tinted, rimCenter + Vector3.down * netH, k_RimRadius * 0.65f);

                // Detector de canasta: justo por debajo del aro.
                var sensor = new GameObject("Detector de canasta");
                sensor.transform.SetParent(parent, false);
                sensor.transform.localPosition = rimCenter + Vector3.down * 0.07f;
                var trigger = sensor.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(k_RimRadius, 0.04f, k_RimRadius);
                sensor.AddComponent<HoopScore>();
                break;
            }

            case FurnitureShape.Ball:
            {
                // Pelota naranja con las costuras negras (discos muy finos algo mayores que la pelota).
                var d = size.x;
                Sphere(parent, tinted, Paint.MainColor(), Vector3.zero, Vector3.one * d);
                var seam = new Color(0.08f, 0.08f, 0.08f);
                Sphere(parent, tinted, Paint.Of(seam), Vector3.zero, new Vector3(d * 1.01f, d * 1.01f, 0.006f));
                Sphere(parent, tinted, Paint.Of(seam), Vector3.zero, new Vector3(0.006f, d * 1.01f, d * 1.01f));
                Sphere(parent, tinted, Paint.Of(seam), Vector3.zero, new Vector3(d * 1.01f, 0.006f, d * 1.01f));

                var go = new GameObject("Collider pelota");
                go.transform.SetParent(parent, false);
                var sphere = go.AddComponent<SphereCollider>();
                sphere.radius = d * 0.5f;
                if (s_BallPhysics == null)
                {
                    s_BallPhysics = new PhysicsMaterial("Pelota")
                    {
                        bounciness = 0.75f,
                        bounceCombine = PhysicsMaterialCombine.Maximum,
                        dynamicFriction = 0.5f,
                        staticFriction = 0.5f,
                    };
                }
                sphere.sharedMaterial = s_BallPhysics;
                break;
            }

            case FurnitureShape.Dartboard:
            {
                // Diana con las medidas reglamentarias (DartBoard calcula los puntos con ellas), mirando a +Z.
                var front = size.z * 0.5f;
                var face = Quaternion.Euler(90f, 0f, 0f);   // el eje del cilindro (Y) pasa a ser Z
                Cylinder(parent, tinted, Paint.MainColor(), Vector3.zero, size.x, size.z).localRotation = face;
                var red = new Color(0.8f, 0.15f, 0.12f);
                var green = new Color(0.1f, 0.55f, 0.25f);
                var cream = new Color(0.93f, 0.88f, 0.75f);
                var black = new Color(0.08f, 0.08f, 0.08f);
                (float radius, Color color)[] rings =
                {
                    (DartBoard.DoubleOuter, red), (DartBoard.DoubleInner, black), (DartBoard.TripleOuter, green),
                    (DartBoard.TripleInner, cream), (DartBoard.OuterBull, green), (DartBoard.Bullseye, red),
                };
                for (var i = 0; i < rings.Length; i++)
                {
                    Cylinder(parent, tinted, Paint.Of(rings[i].color), new Vector3(0f, 0f, front + 0.001f * (i + 1)),
                        rings[i].radius * 2f, 0.001f).localRotation = face;
                }
                // Alambres entre los 20 sectores
                for (var i = 0; i < 10; i++)
                {
                    var wire = Box(parent, tinted, Paint.Of(new Color(0.75f, 0.75f, 0.78f)), new Vector3(0f, 0f, front + 0.0075f),
                        new Vector3(0.002f, DartBoard.DoubleOuter * 2f, 0.002f));
                    wire.localRotation = Quaternion.Euler(0f, 0f, 9f + 18f * i);
                }
                parent.gameObject.AddComponent<DartBoard>();
                break;
            }

            case FurnitureShape.Dart:
            {
                // Dardo con la punta hacia delante (+Z): punta, cuerpo (color principal), varilla y aletas.
                var along = Quaternion.Euler(90f, 0f, 0f);
                var tipL = size.z * 0.2f;
                var barrelL = size.z * 0.3f;
                var shaftL = size.z * 0.25f;
                var z = size.z * 0.5f;
                Cylinder(parent, tinted, Paint.Of(new Color(0.8f, 0.8f, 0.82f)), new Vector3(0f, 0f, z - tipL * 0.5f), 0.003f, tipL)
                    .localRotation = along;
                z -= tipL;
                Cylinder(parent, tinted, Paint.MainColor(), new Vector3(0f, 0f, z - barrelL * 0.5f), 0.012f, barrelL).localRotation = along;
                z -= barrelL;
                Cylinder(parent, tinted, Paint.Of(s_Metal), new Vector3(0f, 0f, z - shaftL * 0.5f), 0.005f, shaftL).localRotation = along;
                z -= shaftL;
                var flightL = size.z * 0.25f;
                Box(parent, tinted, Paint.MainColor(0.3f), new Vector3(0f, 0f, z - flightL * 0.5f + 0.01f), new Vector3(size.x, 0.002f, flightL));
                Box(parent, tinted, Paint.MainColor(0.3f), new Vector3(0f, 0f, z - flightL * 0.5f + 0.01f), new Vector3(0.002f, size.y, flightL));
                AddCollider(parent, Vector3.zero, new Vector3(0.012f, 0.012f, size.z), Quaternion.identity);
                break;
            }
        }
        return tinted;
    }

    // Anillo horizontal de la red (segmentos blancos finos).
    static void Ring(Transform parent, List<TintedPart> tinted, Vector3 center, float radius)
    {
        const int segments = 12;
        var length = 2f * Mathf.PI * radius / segments * 1.05f;
        for (var i = 0; i < segments; i++)
        {
            var angle = 360f * i / segments;
            var rad = angle * Mathf.Deg2Rad;
            var position = center + new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * radius;
            Box(parent, tinted, Paint.Of(Color.white), position, new Vector3(0.005f, 0.005f, length)).localRotation =
                Quaternion.Euler(0f, angle + 90f, 0f);
        }
    }

    // Collider sólido (sin dibujo) para los objetos con colliders propios.
    static void AddCollider(Transform parent, Vector3 position, Vector3 size, Quaternion rotation)
    {
        var go = new GameObject("Collider");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        go.AddComponent<BoxCollider>().size = size;
    }

    /// <summary>Aplica el color principal y el acabado a las piezas del color principal.</summary>
    public static void ApplyLook(List<TintedPart> parts, Color color, int finish)
    {
        finish = Mathf.Clamp(finish, 0, FinishNames.Length - 1);
        var block = new MaterialPropertyBlock();
        foreach (var part in parts)
        {
            if (part.Renderer == null)
                continue;
            var c = part.Shade >= 0f ? Color.Lerp(color, Color.white, part.Shade) : Color.Lerp(color, Color.black, -part.Shade);
            part.Renderer.GetPropertyBlock(block);
            block.SetColor(s_BaseColorId, c);
            block.SetColor(s_ColorId, c);
            block.SetFloat(s_SmoothnessId, s_FinishSmoothness[finish]);
            block.SetFloat(s_GlossinessId, s_FinishSmoothness[finish]);
            block.SetFloat(s_MetallicId, s_FinishMetallic[finish]);
            part.Renderer.SetPropertyBlock(block);
        }
    }

    static Transform Box(Transform parent, List<TintedPart> tinted, Paint paint, Vector3 position, Vector3 size)
        => Part(PrimitiveType.Cube, parent, tinted, paint, position, size);

    // El cilindro de Unity mide 2 de alto y 1 de diámetro.
    static Transform Cylinder(Transform parent, List<TintedPart> tinted, Paint paint, Vector3 position, float diameter, float height)
        => Part(PrimitiveType.Cylinder, parent, tinted, paint, position, new Vector3(diameter, height * 0.5f, diameter));

    static Transform Sphere(Transform parent, List<TintedPart> tinted, Paint paint, Vector3 position, Vector3 size)
        => Part(PrimitiveType.Sphere, parent, tinted, paint, position, size);

    static Transform Part(PrimitiveType type, Transform parent, List<TintedPart> tinted, Paint paint, Vector3 position, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        // Sin collider (al instante: si no, durante un frame formaría parte del cuerpo físico del mueble).
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = type.ToString();
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;

        var renderer = go.GetComponent<Renderer>();
        renderer.sharedMaterial = SharedMaterial;
        if (paint.Main)
        {
            // El color lo pone ApplyLook.
            tinted.Add(new TintedPart { Renderer = renderer, Shade = paint.Shade });
            return go.transform;
        }
        var block = new MaterialPropertyBlock();
        block.SetColor(s_BaseColorId, paint.Fixed);
        block.SetColor(s_ColorId, paint.Fixed);
        block.SetFloat(s_SmoothnessId, 0.15f);
        block.SetFloat(s_GlossinessId, 0.15f);
        block.SetFloat(s_MetallicId, 0f);
        renderer.SetPropertyBlock(block);
        return go.transform;
    }
}
