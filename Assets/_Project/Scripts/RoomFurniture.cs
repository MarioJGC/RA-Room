using System.Collections;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using Oculus.Interaction;
using UnityEngine;

/// <summary>
/// Muebles virtuales de RA Room.
///
/// Toma como plantilla el objeto que se puede coger con la mano que crea el Building Block "Grab Interaction"
/// (el cubo de Meta, ya configurado para las manos) y, cuando se le pide desde el catálogo de la palma (HandMenu),
/// crea a partir de él un objeto del catálogo con su forma, tamaño y color. Los objetos tienen física: caen sobre la
/// malla de la habitación y chocan con paredes y muebles reales; FurniturePlacement aplica las reglas de colocación.
///
/// También lleva la selección: el último objeto que se coge (o se crea) queda seleccionado, con un marcador encima,
/// y el menú puede cambiarle el color y el acabado, duplicarlo o borrarlo, o reiniciar toda la decoración.
///
/// Se crea solo al cargar la escena (no hace falta añadirlo a mano).
/// </summary>
public class RoomFurniture : MonoBehaviour
{
    public struct FurnitureType
    {
        public string Name;
        public FurnitureShape Shape;
        public PlacementRule Rule;
        public Vector3 Size;   // metros (caja que lo envuelve: física y agarre)
        public Color Color;    // color principal (tapicería, pantalla, marco, tabla, maceta, aro, pelota...)
        public float Mass;     // kg

        public FurnitureType(string name, FurnitureShape shape, PlacementRule rule, Vector3 size, Color color, float mass)
        {
            Name = name;
            Shape = shape;
            Rule = rule;
            Size = size;
            Color = color;
            Mass = mass;
        }
    }

    public static readonly FurnitureType[] Catalog =
    {
        new FurnitureType("Sofá", FurnitureShape.Sofa, PlacementRule.Floor, new Vector3(1.6f, 0.8f, 0.8f), new Color(0.35f, 0.45f, 0.65f), 40f),
        new FurnitureType("Lámpara", FurnitureShape.Lamp, PlacementRule.Table, new Vector3(0.22f, 0.45f, 0.22f), new Color(0.95f, 0.88f, 0.65f), 2f),
        new FurnitureType("Cuadro", FurnitureShape.Picture, PlacementRule.Wall, new Vector3(0.6f, 0.4f, 0.03f), new Color(0.3f, 0.2f, 0.12f), 1.5f),
        new FurnitureType("Balda", FurnitureShape.Shelf, PlacementRule.Wall, new Vector3(0.8f, 0.12f, 0.25f), new Color(0.65f, 0.45f, 0.28f), 3f),
        new FurnitureType("Planta", FurnitureShape.Plant, PlacementRule.Table, new Vector3(0.25f, 0.5f, 0.25f), new Color(0.75f, 0.4f, 0.25f), 1.5f),
        new FurnitureType("Silla", FurnitureShape.Chair, PlacementRule.Floor, new Vector3(0.45f, 0.9f, 0.5f), new Color(0.6f, 0.4f, 0.24f), 5f),
        new FurnitureType("Cama", FurnitureShape.Bed, PlacementRule.Floor, new Vector3(1f, 0.8f, 2f), new Color(0.35f, 0.5f, 0.7f), 60f),
        new FurnitureType("Canasta", FurnitureShape.Hoop, PlacementRule.Wall, new Vector3(0.6f, 0.55f, 0.45f), new Color(0.9f, 0.35f, 0.1f), 4f),
        new FurnitureType("Pelota", FurnitureShape.Ball, PlacementRule.Free,
            Vector3.one * FurnitureModels.BallDiameter, new Color(0.9f, 0.45f, 0.12f), 0.6f),
        new FurnitureType("Diana", FurnitureShape.Dartboard, PlacementRule.Wall, new Vector3(0.45f, 0.45f, 0.04f), new Color(0.12f, 0.12f, 0.12f), 3f),
        new FurnitureType("Dardo", FurnitureShape.Dart, PlacementRule.Free, new Vector3(0.04f, 0.04f, 0.16f), new Color(0.2f, 0.4f, 0.85f), 0.03f),
    };

    /// <summary>Colores que se pueden elegir desde el menú.</summary>
    public static readonly (string Name, Color Color)[] Palette =
    {
        ("Azul", new Color(0.3f, 0.45f, 0.75f)),
        ("Rojo", new Color(0.75f, 0.22f, 0.22f)),
        ("Verde", new Color(0.3f, 0.6f, 0.35f)),
        ("Amarillo", new Color(0.95f, 0.8f, 0.3f)),
        ("Blanco", new Color(0.92f, 0.92f, 0.9f)),
        ("Madera", new Color(0.55f, 0.36f, 0.22f)),
    };

    public static RoomFurniture Instance { get; private set; }

    /// <summary>La habitación está cargada y hay plantilla: ya se pueden crear muebles.</summary>
    public bool Ready { get; private set; }

    /// <summary>Altura del suelo de la habitación (plano de suelo de MR Utility Kit).</summary>
    public float FloorY => m_FloorY;

    /// <summary>Nombre del objeto seleccionado, o null si no hay ninguno.</summary>
    public string SelectedName => m_Selected != null ? m_Selected.Type.Name : null;

    /// <summary>Acabado del objeto seleccionado, o null si no hay ninguno.</summary>
    public string SelectedFinishName => m_Selected != null ? FurnitureModels.FinishNames[m_Selected.Finish] : null;

    public int Count => m_Items.Count;

    const int k_MaxItems = 16;            // si se supera, se borra el más antiguo
    const float k_FallLimit = 2f;         // metros por debajo del suelo para considerar que se ha caído
    const int k_MaxFalls = 3;             // caídas seguidas antes de quitar el mueble
    const float k_MinScale = 0.5f;        // tamaño mínimo y máximo al escalar con las dos manos (respecto al original)
    const float k_MaxScale = 2f;

    class Item
    {
        public Rigidbody Body;
        public FurnitureType Type;
        public Vector3 SpawnPoint;
        public int Falls;
        public FurniturePlacement Placement;
        public List<TintedPart> Parts;
        public Color Color;
        public int Finish;
    }

    readonly List<Item> m_Items = new List<Item>();
    GameObject m_Template;
    Vector3 m_TemplateSize;
    float m_FloorY;
    Item m_Selected;
    Transform m_Marker;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<RoomFurniture>() == null)
            new GameObject("RA Room Furniture").AddComponent<RoomFurniture>();
    }

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    IEnumerator Start()
    {
        var template = FindAnyObjectByType<Grabbable>();
        if (template == null)
        {
            Debug.LogWarning("[RA Room] Muebles: no hay ningún objeto que se pueda coger en la escena. "
                + "Añade el Building Block 'Grab Interaction' (Meta XR SDK > Building Blocks > Interaction).");
            yield break;
        }
        // La plantilla no se usa directamente: se mide, se oculta y se clona.
        m_Template = template.gameObject;
        m_TemplateSize = MeasureRenderers(m_Template);
        m_Template.SetActive(false);
        CreateMarker();

        // Esperar a que MR Utility Kit cargue la habitación y a que Effect Mesh cree la malla con colliders.
        while (MRUK.Instance == null)
            yield return null;
        var loaded = false;
        MRUK.Instance.RegisterSceneLoadedCallback(() => loaded = true);
        while (!loaded)
            yield return null;
        yield return new WaitForSeconds(0.5f);

        var room = MRUK.Instance.GetCurrentRoom();
#pragma warning disable CS0618 // FloorAnchor: la habitación tiene un solo suelo
        m_FloorY = room != null && room.FloorAnchor != null ? room.FloorAnchor.transform.position.y : 0f;
#pragma warning restore CS0618
        CreateSafetyFloor();
        Ready = true;
        Debug.Log("[RA Room] Muebles: listos para invocar (suelo a " + m_FloorY.ToString("F2") + " m, habitación "
            + (room != null ? room.name : "sin cargar") + ").");
    }

    // ---------------------------------------------------------------- crear

    /// <summary>
    /// Crea el objeto <paramref name="typeIndex"/> con su base en <paramref name="position"/> (o encima de lo que
    /// haya debajo), mirando hacia <paramref name="facing"/>, y lo selecciona. Devuelve null si aún no está listo.
    /// </summary>
    public Rigidbody Spawn(int typeIndex, Vector3 position, Vector3 facing)
    {
        if (!Ready)
            return null;
        var type = Catalog[Mathf.Clamp(typeIndex, 0, Catalog.Length - 1)];
        var item = CreateItem(type, position);
        if (item == null)
            return null;
        Place(item, facing);
        item.Placement.AfterSpawn();
        Select(item);
        Debug.Log("[RA Room] Muebles: invocado '" + type.Name + "' (" + m_Items.Count + " en la habitación).");
        return item.Body;
    }

    Item CreateItem(FurnitureType type, Vector3 spawnPoint)
    {
        var body = CreateBody(type, out var parts);
        if (body == null)
            return null;

        if (m_Items.Count >= k_MaxItems)
            Remove(m_Items[0]);

        var item = new Item { Body = body, Type = type, SpawnPoint = spawnPoint, Parts = parts, Color = type.Color };
        FurnitureModels.ApplyLook(parts, item.Color, item.Finish);
        item.Placement = body.gameObject.AddComponent<FurniturePlacement>();
        item.Placement.Init(type.Name, type.Rule, type.Size);
        if (type.Shape == FurnitureShape.Dart)
            body.gameObject.AddComponent<DartStick>().Init(type.Size.z);
        m_Items.Add(item);
        return item;
    }

    // ---------------------------------------------------------------- selección y menú

    /// <summary>Selecciona el objeto (lo llama FurniturePlacement al cogerlo con la mano).</summary>
    public void Select(FurniturePlacement placement)
    {
        foreach (var item in m_Items)
        {
            if (item.Placement == placement)
            {
                Select(item);
                return;
            }
        }
    }

    void Select(Item item)
    {
        m_Selected = item;
    }

    public bool SetSelectedColor(Color color)
    {
        if (m_Selected == null)
            return false;
        m_Selected.Color = color;
        FurnitureModels.ApplyLook(m_Selected.Parts, m_Selected.Color, m_Selected.Finish);
        return true;
    }

    /// <summary>Pasa al siguiente acabado (mate, brillante, metálico). Devuelve su nombre, o null si no hay selección.</summary>
    public string CycleSelectedFinish()
    {
        if (m_Selected == null)
            return null;
        m_Selected.Finish = (m_Selected.Finish + 1) % FurnitureModels.FinishNames.Length;
        FurnitureModels.ApplyLook(m_Selected.Parts, m_Selected.Color, m_Selected.Finish);
        return FurnitureModels.FinishNames[m_Selected.Finish];
    }

    /// <summary>Crea una copia del objeto seleccionado (mismo color, acabado y tamaño) a su lado, y la selecciona.</summary>
    public bool DuplicateSelected()
    {
        var source = m_Selected;
        if (source == null || source.Body == null)
            return false;
        var copy = CreateItem(source.Type, source.SpawnPoint);
        if (copy == null)
            return false;

        copy.Color = source.Color;
        copy.Finish = source.Finish;
        FurnitureModels.ApplyLook(copy.Parts, copy.Color, copy.Finish);
        copy.Body.transform.localScale = source.Body.transform.localScale;

        // Al lado (a la derecha del original, según hacia dónde mira), con el mismo giro.
        var t = source.Body.transform;
        var width = source.Placement.Size.x;
        var position = t.position + t.right * (width + 0.05f);
        copy.Placement.PlaceAt(position, t.rotation);
        Select(copy);
        Debug.Log("[RA Room] Muebles: duplicado '" + source.Type.Name + "' (" + m_Items.Count + " en la habitación).");
        return true;
    }

    public bool DeleteSelected()
    {
        if (m_Selected == null)
            return false;
        Debug.Log("[RA Room] Muebles: borrado '" + m_Selected.Type.Name + "'.");
        Remove(m_Selected);
        return true;
    }

    /// <summary>Quita todos los objetos para empezar la decoración de nuevo.</summary>
    public void ResetAll()
    {
        while (m_Items.Count > 0)
            Remove(m_Items[m_Items.Count - 1]);
        Debug.Log("[RA Room] Muebles: decoración reiniciada.");
    }

    void Remove(Item item)
    {
        if (item.Body != null)
            Destroy(item.Body.gameObject);
        m_Items.Remove(item);
        if (m_Selected == item)
            m_Selected = null;
    }

    // ---------------------------------------------------------------- cada frame

    void Update()
    {
        // Red de seguridad: si aun así un mueble acaba muy por debajo del suelo, vuelve a aparecer donde se invocó;
        // si le pasa varias veces seguidas, se quita (para no entrar en un bucle de caídas).
        for (var i = m_Items.Count - 1; i >= 0; i--)
        {
            var item = m_Items[i];
            if (item.Body == null)
            {
                Remove(item);
                continue;
            }
            if (item.Body.position.y > m_FloorY - k_FallLimit)
                continue;
            item.Falls++;
            if (item.Falls > k_MaxFalls)
            {
                Debug.LogWarning("[RA Room] Muebles: '" + item.Type.Name + "' sigue cayendo por debajo del suelo; se quita.");
                Remove(item);
                continue;
            }
            Debug.Log("[RA Room] Muebles: '" + item.Type.Name + "' ha atravesado el suelo; vuelve a aparecer.");
            Place(item, Vector3.ProjectOnPlane(item.Body.transform.forward, Vector3.up));
            item.Placement.AfterSpawn();
        }

        UpdateMarker();
    }

    // Marcador del objeto seleccionado: un rombo que flota y gira encima de él.
    void CreateMarker()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Marcador de selección";
        DestroyImmediate(go.GetComponent<Collider>());
        var renderer = go.GetComponent<Renderer>();
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var material = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
        material.SetColor("_BaseColor", new Color(0.35f, 0.85f, 1f));
        material.color = new Color(0.35f, 0.85f, 1f);
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m_Marker = go.transform;
        m_Marker.SetParent(transform, false);
        m_Marker.localScale = Vector3.one * 0.04f;
        go.SetActive(false);
    }

    void UpdateMarker()
    {
        if (m_Marker == null)
            return;
        var visible = m_Selected != null && m_Selected.Body != null;
        if (m_Marker.gameObject.activeSelf != visible)
            m_Marker.gameObject.SetActive(visible);
        if (!visible)
            return;
        var top = m_Selected.Body.transform.position.y + m_Selected.Placement.Size.y * 0.5f;
        var bob = Mathf.Sin(Time.time * 3f) * 0.015f;
        m_Marker.position = new Vector3(m_Selected.Body.transform.position.x, top + 0.1f + bob, m_Selected.Body.transform.position.z);
        m_Marker.rotation = Quaternion.Euler(45f, Time.time * 90f, 45f);
    }

    // La malla de la habitación puede tener agujeros en el suelo (zonas que no se escanearon bien, por ejemplo donde
    // estaba el usuario). Un suelo plano invisible a la altura del suelo real evita que los muebles caigan por ellos.
    void CreateSafetyFloor()
    {
        var floor = new GameObject("Suelo de seguridad");
        floor.transform.SetParent(transform, false);
        const float thickness = 0.5f;
        floor.transform.position = new Vector3(0f, m_FloorY - thickness * 0.5f, 0f);
        var box = floor.AddComponent<BoxCollider>();
        box.size = new Vector3(200f, thickness, 200f);
    }

    // ---------------------------------------------------------------- construcción de un objeto

    Rigidbody CreateBody(FurnitureType type, out List<TintedPart> parts)
    {
        parts = null;
        var go = Instantiate(m_Template, m_Template.transform.parent);
        go.name = type.Name;

        // Escala para que el mueble mida lo que dice el catálogo.
        var scale = m_Template.transform.localScale;
        go.transform.localScale = new Vector3(
            scale.x * type.Size.x / Mathf.Max(m_TemplateSize.x, 1e-3f),
            scale.y * type.Size.y / Mathf.Max(m_TemplateSize.y, 1e-3f),
            scale.z * type.Size.z / Mathf.Max(m_TemplateSize.z, 1e-3f));

        // Se oculta el cubo de la plantilla y se pone la forma del objeto (sofá, lámpara...) en su lugar. Las piezas
        // van en un hijo que deshace la escala del objeto, para poder construirlas en metros.
        foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            renderer.enabled = false;
        var model = new GameObject("Modelo").transform;
        model.SetParent(go.transform, false);
        var rootScale = go.transform.localScale;
        model.localScale = new Vector3(1f / rootScale.x, 1f / rootScale.y, 1f / rootScale.z);
        // Colliders de la plantilla (la caja del objeto), antes de añadir los propios de la canasta o la pelota.
        var boxColliders = go.GetComponentsInChildren<Collider>(true);
        parts = FurnitureModels.Build(type.Shape, model, type.Size, type.Color);

        var body = go.GetComponent<Rigidbody>();
        if (body == null)
        {
            Debug.LogWarning("[RA Room] Muebles: la plantilla no tiene Rigidbody; '" + type.Name + "' no tendrá física.");
            Destroy(go);
            return null;
        }

        // El cubo del bloque "Grab Interaction" trae el collider como trigger (no choca con nada):
        // para que el mueble se apoye en la malla de la habitación tiene que ser un collider sólido.
        // En la canasta y la pelota la caja sigue siendo trigger (solo para cogerlos con la mano): chocan con sus
        // colliders propios (tablero y aro, esfera), para que la pelota pueda pasar por dentro del aro y botar.
        var ownColliders = FurnitureModels.HasOwnColliders(type.Shape);
        foreach (var collider in boxColliders)
            collider.isTrigger = ownColliders;

        // Física: cae, choca con la malla de la habitación y se queda donde se suelta.
        body.isKinematic = false;
        body.useGravity = true;
        body.mass = type.Mass;
        body.linearDamping = 0.5f;
        body.angularDamping = 2f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        if (type.Rule == PlacementRule.Free)
        {
            // La pelota rueda y vuela: casi sin frenado.
            body.linearDamping = 0.05f;
            body.angularDamping = 0.3f;
        }

        var grabbable = go.GetComponent<Grabbable>();
        if (grabbable != null)
        {
            grabbable.InjectOptionalKinematicWhileSelected(true);
            grabbable.InjectOptionalThrowWhenUnselected(true);

            // Con una mano: mover y girar (solo alrededor del eje vertical, el mueble siempre de pie).
            // Con las dos: además, cambiar el tamaño separando o juntando las manos (entre la mitad y el doble).
            var transformer = go.AddComponent<GrabFreeTransformer>();
            transformer.InjectOptionalRotationConstraints(new TransformerUtils.RotationConstraints
            {
                XAxis = Locked(0f, 0f),
                YAxis = new TransformerUtils.ConstrainedAxis(),
                ZAxis = Locked(0f, 0f),
            });
            transformer.InjectOptionalScaleConstraints(new TransformerUtils.ScaleConstraints
            {
                ConstraintsAreRelative = true,
                XAxis = Locked(k_MinScale, k_MaxScale),
                YAxis = Locked(k_MinScale, k_MaxScale),
                ZAxis = Locked(k_MinScale, k_MaxScale),
            });
            grabbable.InjectOptionalOneGrabTransformer(transformer);
            grabbable.InjectOptionalTwoGrabTransformer(transformer);
        }

        go.SetActive(true);
        return body;
    }

    static TransformerUtils.ConstrainedAxis Locked(float min, float max) => new TransformerUtils.ConstrainedAxis
    {
        ConstrainAxis = true,
        AxisRange = new TransformerUtils.FloatRange { Min = min, Max = max },
    };

    // En el punto de invocación, apoyado encima de la primera superficie que haya debajo (suelo, mesa, malla...).
    void Place(Item item, Vector3 facing)
    {
        if (facing.sqrMagnitude < 1e-4f)
            facing = Vector3.forward;
        var size = item.Placement.Size;
        var top = item.SpawnPoint + Vector3.up * 0.05f;

        var surfaceY = m_FloorY;
        item.Body.detectCollisions = false;
        if (Physics.Raycast(top, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
            surfaceY = hit.point.y;
        item.Body.detectCollisions = true;

        // La base del mueble, como mínimo a la altura de la superficie de debajo: así nunca nace dentro de ella.
        var baseY = Mathf.Max(item.SpawnPoint.y, surfaceY);
        var position = new Vector3(item.SpawnPoint.x, baseY + size.y * 0.5f + 0.02f, item.SpawnPoint.z);
        var rotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
        if (!item.Body.isKinematic)
        {
            item.Body.linearVelocity = Vector3.zero;
            item.Body.angularVelocity = Vector3.zero;
        }
        item.Body.transform.SetPositionAndRotation(position, rotation);
        item.Body.position = position;
        item.Body.rotation = rotation;
    }

    static Vector3 MeasureRenderers(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return Vector3.one;
        // Tamaño en el espacio local de la raíz, para que no dependa de su rotación.
        var root = go.transform;
        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        foreach (var renderer in renderers)
        {
            var b = renderer.localBounds;
            for (var c = 0; c < 8; c++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                var p = root.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }
        // Medida en metros con la escala actual de la raíz.
        return Vector3.Scale(max - min, root.localScale);
    }
}
