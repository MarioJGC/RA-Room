using Meta.XR.MRUtilityKit;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Dónde se puede colocar cada objeto del catálogo.</summary>
public enum PlacementRule
{
    Floor,   // en el suelo (sofá)
    Table,   // encima de una mesa o de lo que haya debajo: suelo, balda... (lámpara, planta)
    Wall,    // pegado a una pared, mirando a la habitación (cuadro, balda, canasta, diana)
    Free,    // sin regla: se suelta o se lanza y queda donde caiga (pelota, dardo)
}

/// <summary>
/// Reglas de colocación de un objeto con los planos de la habitación que da MR Utility Kit (suelo, mesas, paredes).
///
/// Mientras el usuario arrastra el objeto, una silueta muestra dónde va a quedar: verde si el sitio vale, roja si
/// no. Al soltarlo:
///  - Suelo: queda de pie sobre el suelo, con el mismo giro.
///  - Mesa: si hay una mesa debajo, queda de pie encima; si no, sobre lo que haya debajo (suelo, una balda...).
///  - Pared: se pega a la pared más cercana, de espaldas a ella, y queda fijo (no cae). Cada pared tiene su
///    orientación: al llevarlo de una pared a otra, se gira para quedar plano contra la nueva. Si se suelta lejos de
///    cualquier pared, vuelve a donde estaba.
///
/// RoomFurniture lo añade a cada objeto al crearlo.
/// </summary>
public class FurniturePlacement : MonoBehaviour
{
    const float k_WallSnapDistance = 0.5f;   // como mucho a esta distancia de una pared para pegarse a ella
    const float k_WallGap = 0.003f;          // separación con la pared (evita parpadeos)
    const float k_SurfaceGap = 0.005f;       // separación con la superficie de apoyo
    const float k_DownSearch = 3f;           // distancia de búsqueda hacia abajo (mesa, suelo)
    const float k_Skin = 0.005f;             // al chocar con la habitación, se para a esta distancia
    const float k_OverlapTolerance = 0.03f;  // la malla escaneada tiene bultos de unos cm: se toleran al validar

    const MRUKAnchor.SceneLabels k_WallLabels = MRUKAnchor.SceneLabels.WALL_FACE | MRUKAnchor.SceneLabels.INVISIBLE_WALL_FACE;

    static Material s_ValidMaterial;
    static Material s_InvalidMaterial;

    string m_Name;
    PlacementRule m_Rule;
    Vector3 m_BaseSize;
    float m_BaseScale;
    Rigidbody m_Body;
    Grabbable m_Grabbable;
    Collider[] m_OwnColliders;
    readonly RaycastHit[] m_Hits = new RaycastHit[16];
    static readonly Collider[] s_Overlaps = new Collider[32];

    Vector3 m_HeldPosition;      // última posición, giro y tamaño permitidos mientras se arrastra
    Quaternion m_HeldRotation;
    Vector3 m_HeldScale;

    bool m_WasGrabbed;
    bool m_HasValidPose;
    Vector3 m_ValidPosition;
    Quaternion m_ValidRotation;

    Transform m_Preview;
    Renderer m_PreviewRenderer;

    TextMeshPro m_ScaleLabel;
    float m_ShowScaleUntil;

    public PlacementRule Rule => m_Rule;

    /// <summary>Cuánto se ha escalado con las dos manos (1 = tamaño original).</summary>
    public float ScaleFactor => transform.localScale.x / m_BaseScale;

    /// <summary>Tamaño actual en metros (caja que lo envuelve).</summary>
    public Vector3 Size => m_BaseSize * ScaleFactor;

    public void Init(string displayName, PlacementRule rule, Vector3 size)
    {
        m_Name = displayName;
        m_Rule = rule;
        m_BaseSize = size;
        m_BaseScale = Mathf.Max(transform.localScale.x, 1e-4f);
        m_Body = GetComponent<Rigidbody>();
        m_Grabbable = GetComponent<Grabbable>();
        m_OwnColliders = GetComponentsInChildren<Collider>(true);
    }

    /// <summary>Recién creado: los objetos de pared van directamente a la pared que hay delante del usuario.</summary>
    public void AfterSpawn()
    {
        if (m_Rule != PlacementRule.Wall)
        {
            // Si luego se suelta en un sitio no válido, vuelve aquí (y cae sobre lo que haya debajo).
            Remember(transform.position, transform.rotation);
            return;
        }
        if (TryGetWallInFront(out var position, out var rotation, out var anchor))
        {
            Apply(position, rotation, true);
            Remember(position, rotation);
            Debug.Log("[RA Room] Colocación: '" + m_Name + "' en la pared de delante (" + anchor.name + ").");
        }
        else
        {
            Debug.LogWarning("[RA Room] Colocación: no se ha encontrado ninguna pared para '" + m_Name + "'.");
        }
    }

    // La mano mueve el objeto durante Update (Interaction SDK); aquí, después, se corrige ese movimiento para que no
    // atraviese la habitación y se actualiza la silueta.
    void LateUpdate()
    {
        var grabbed = m_Grabbable != null && m_Grabbable.SelectingPointsCount > 0;
        if (grabbed)
        {
            if (!m_WasGrabbed)
            {
                m_HeldPosition = transform.position;
                m_HeldRotation = transform.rotation;
                m_HeldScale = transform.localScale;
                // El objeto que se coge pasa a ser el seleccionado (el que edita el menú).
                if (RoomFurniture.Instance != null)
                    RoomFurniture.Instance.Select(this);
            }
            ConstrainToRoom();
            if (m_Rule != PlacementRule.Free)
                ShowPreview();
        }
        else if (m_WasGrabbed && m_Rule != PlacementRule.Free)
        {
            // La pelota no se recoloca al soltarla: así conserva la velocidad del lanzamiento.
            OnReleased();
        }
        m_WasGrabbed = grabbed;
        UpdateScaleLabel();
    }

    // Mientras se escala con las dos manos, encima del objeto se ve su tamaño respecto al original (p. ej. "150 %").
    void UpdateScaleLabel()
    {
        var show = Time.unscaledTime < m_ShowScaleUntil;
        if (!show)
        {
            if (m_ScaleLabel != null && m_ScaleLabel.gameObject.activeSelf)
                m_ScaleLabel.gameObject.SetActive(false);
            return;
        }
        if (m_ScaleLabel == null)
        {
            var go = new GameObject("Tamaño " + m_Name);
            m_ScaleLabel = go.AddComponent<TextMeshPro>();
            m_ScaleLabel.fontSize = 0.6f;
            m_ScaleLabel.alignment = TextAlignmentOptions.Center;
            m_ScaleLabel.textWrappingMode = TextWrappingModes.NoWrap;
            m_ScaleLabel.color = Color.white;
            m_ScaleLabel.outlineWidth = 0.2f;
            m_ScaleLabel.outlineColor = Color.black;
        }
        if (!m_ScaleLabel.gameObject.activeSelf)
            m_ScaleLabel.gameObject.SetActive(true);
        m_ScaleLabel.text = Mathf.RoundToInt(ScaleFactor * 100f) + " %";
        var position = transform.position + Vector3.up * (Size.y * 0.5f + 0.1f);
        var camera = Camera.main;
        var rotation = camera != null ? Quaternion.LookRotation(position - camera.transform.position, Vector3.up) : Quaternion.identity;
        m_ScaleLabel.transform.SetPositionAndRotation(position, rotation);
    }

    // ---------------------------------------------------------------- colisión con la malla al arrastrar

    // El objeto va de la última posición permitida hacia donde lo lleva la mano. Si por el camino choca con la malla de
    // la habitación (paredes, muebles reales, suelo), se para justo en el contacto: sigue el contorno escaneado.
    void ConstrainToRoom()
    {
        var desiredPosition = transform.position;
        var desiredRotation = transform.rotation;
        var from = m_HeldPosition;
        var position = desiredPosition;

        var delta = desiredPosition - from;
        var distance = delta.magnitude;
        if (distance > 1e-4f)
        {
            var direction = delta / distance;
            if (TryCastAgainstRoom(from, desiredRotation, direction, distance, out var hitDistance))
                position = from + direction * Mathf.Max(0f, hitDistance - k_Skin);
        }

        // Si al girarlo se mete en la habitación, se mantiene el giro anterior (o, si aun así choca, se queda quieto).
        // Si ya estaba metido (por ejemplo, al cogerlo), se le deja moverse para que pueda salir.
        var rotation = desiredRotation;
        if (OverlapsRoom(position, rotation) && !OverlapsRoom(m_HeldPosition, m_HeldRotation))
        {
            rotation = m_HeldRotation;
            if (OverlapsRoom(position, rotation))
                position = m_HeldPosition;
        }

        if (position != desiredPosition || rotation != desiredRotation)
            transform.SetPositionAndRotation(position, rotation);

        // Al agrandarlo con las dos manos tampoco puede meterse en la habitación: si pasa, vuelve al tamaño anterior.
        if (transform.localScale != m_HeldScale && OverlapsRoom(position, rotation))
        {
            var newScale = transform.localScale;
            transform.localScale = m_HeldScale;
            if (OverlapsRoom(position, rotation))
                transform.localScale = newScale;   // ya chocaba antes: no se bloquea
        }
        if (transform.localScale != m_HeldScale)
            m_ShowScaleUntil = Time.unscaledTime + 1.5f;
        m_HeldPosition = position;
        m_HeldRotation = rotation;
        m_HeldScale = transform.localScale;
    }

    bool TryCastAgainstRoom(Vector3 from, Quaternion rotation, Vector3 direction, float distance, out float hitDistance)
    {
        hitDistance = float.MaxValue;
        var halfExtents = Size * 0.5f * 0.98f;
        var count = Physics.BoxCastNonAlloc(from, halfExtents, direction, m_Hits, rotation, distance, ~0,
            QueryTriggerInteraction.Ignore);
        for (var i = 0; i < count; i++)
        {
            var hit = m_Hits[i];
            // Distancia 0 = ya estaba tocándolo al empezar: no bloquea (así se puede despegar).
            if (hit.distance <= 0f || !IsRoom(hit.collider))
                continue;
            hitDistance = Mathf.Min(hitDistance, hit.distance);
        }
        return hitDistance < float.MaxValue;
    }

    /// <summary>¿El objeto, en esa posición, se mete dentro de la habitación escaneada (con algo de tolerancia)?</summary>
    bool OverlapsRoom(Vector3 position, Quaternion rotation)
    {
        var halfExtents = Vector3.Max(Size * 0.5f - Vector3.one * k_OverlapTolerance, Vector3.one * 0.005f);
        var count = Physics.OverlapBoxNonAlloc(position, halfExtents, s_Overlaps, rotation, ~0, QueryTriggerInteraction.Ignore);
        for (var i = 0; i < count; i++)
        {
            if (IsRoom(s_Overlaps[i]))
                return true;
        }
        return false;
    }

    // La habitación: colliders sin cuerpo físico (malla de Effect Mesh, suelo de seguridad). Los muebles virtuales
    // tienen Rigidbody y no cuentan (se pueden apilar unos sobre otros).
    bool IsRoom(Collider collider) => collider != null && collider.attachedRigidbody == null && !IsOwnCollider(collider);

    void OnDestroy()
    {
        if (m_Preview != null)
            Destroy(m_Preview.gameObject);
        if (m_ScaleLabel != null)
            Destroy(m_ScaleLabel.gameObject);
    }

    // ---------------------------------------------------------------- soltar

    void OnReleased()
    {
        HidePreview();
        if (TryGetTarget(out var position, out var rotation, out var where))
        {
            Apply(position, rotation, m_Rule == PlacementRule.Wall);
            Remember(position, rotation);
            Debug.Log("[RA Room] Colocación: '" + m_Name + "' " + where + ".");
        }
        else if (m_HasValidPose)
        {
            Apply(m_ValidPosition, m_ValidRotation, m_Rule == PlacementRule.Wall);
            Debug.Log("[RA Room] Colocación: '" + m_Name + "' " + where + "; vuelve a donde estaba.");
        }
    }

    /// <summary>
    /// Coloca el objeto cerca de <paramref name="position"/> siguiendo su regla (suelo, mesa, pared). Si ahí no hay
    /// un sitio válido, se queda en esa posición (los de suelo y mesa caen sobre lo que haya debajo).
    /// </summary>
    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        Apply(position, rotation, m_Rule == PlacementRule.Wall);
        if (TryGetTarget(out var target, out var targetRotation, out _))
        {
            position = target;
            rotation = targetRotation;
            Apply(position, rotation, m_Rule == PlacementRule.Wall);
        }
        Remember(position, rotation);
    }

    void Apply(Vector3 position, Quaternion rotation, bool fixedInPlace)
    {
        m_Body.isKinematic = fixedInPlace;
        if (!fixedInPlace)
        {
            m_Body.linearVelocity = Vector3.zero;
            m_Body.angularVelocity = Vector3.zero;
        }
        transform.SetPositionAndRotation(position, rotation);
        m_Body.position = position;
        m_Body.rotation = rotation;
    }

    void Remember(Vector3 position, Quaternion rotation)
    {
        m_HasValidPose = true;
        m_ValidPosition = position;
        m_ValidRotation = rotation;
    }

    // ---------------------------------------------------------------- dónde quedaría

    /// <summary>
    /// Sitio donde quedaría el objeto si se soltara ahora. False si no hay un sitio válido: no hay superficie que lo
    /// admita (un cuadro lejos de las paredes) o el sitio se mete dentro de un objeto real escaneado.
    /// <paramref name="where"/> describe el sitio o, si no vale, el motivo.
    /// </summary>
    bool TryGetTarget(out Vector3 position, out Quaternion rotation, out string where)
    {
        if (!TryGetSurfaceTarget(out position, out rotation, out where))
        {
            where = "no tiene una pared cerca";
            return false;
        }
        if (OverlapsRoom(position, rotation))
        {
            where = "se metería dentro de un objeto real";
            return false;
        }
        return true;
    }

    bool TryGetSurfaceTarget(out Vector3 position, out Quaternion rotation, out string where)
    {
        var upright = Quaternion.LookRotation(HorizontalForward(), Vector3.up);
        var half = Size.y * 0.5f;
        switch (m_Rule)
        {
            case PlacementRule.Floor:
            {
                var floorY = RoomFurniture.Instance != null ? RoomFurniture.Instance.FloorY : 0f;
                var p = transform.position;
                position = new Vector3(p.x, floorY + half + k_SurfaceGap, p.z);
                rotation = upright;
                where = "en el suelo";
                return true;
            }

            case PlacementRule.Table:
            {
                var p = transform.position;
                // Primero las mesas que reconoce el visor (plano superior de la etiqueta TABLE)...
                var room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
                if (room != null && room.Raycast(new Ray(p, Vector3.down), k_DownSearch,
                        new LabelFilter(MRUKAnchor.SceneLabels.TABLE), out var tableHit, out var table))
                {
                    position = new Vector3(p.x, tableHit.point.y + half + k_SurfaceGap, p.z);
                    rotation = upright;
                    where = "encima de la mesa (" + table.name + ")";
                    return true;
                }
                // ...y si no, lo que haya debajo con colisión: suelo, malla, una balda...
                if (TryRaycastDown(p, out var hit))
                {
                    position = new Vector3(p.x, hit.point.y + half + k_SurfaceGap, p.z);
                    rotation = upright;
                    where = "encima de '" + hit.collider.name + "'";
                    return true;
                }
                position = p;
                rotation = upright;
                where = "donde se ha soltado";
                return true;
            }

            case PlacementRule.Free:
            {
                position = transform.position;
                rotation = transform.rotation;
                where = "donde se ha soltado";
                return true;
            }

            default:
            {
                var ok = TryGetClosestWall(transform.position, k_WallSnapDistance, out position, out rotation, out var wall);
                where = ok ? "en la pared " + wall.name : "";
                return ok;
            }
        }
    }

    Vector3 HorizontalForward()
    {
        var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.ProjectOnPlane(transform.up, Vector3.up);
        return forward.sqrMagnitude < 1e-4f ? Vector3.forward : forward.normalized;
    }

    bool TryRaycastDown(Vector3 from, out RaycastHit best)
    {
        best = default;
        var count = Physics.RaycastNonAlloc(from, Vector3.down, m_Hits, k_DownSearch, ~0, QueryTriggerInteraction.Ignore);
        var bestDistance = float.MaxValue;
        for (var i = 0; i < count; i++)
        {
            if (IsOwnCollider(m_Hits[i].collider) || m_Hits[i].distance >= bestDistance)
                continue;
            bestDistance = m_Hits[i].distance;
            best = m_Hits[i];
        }
        return bestDistance < float.MaxValue;
    }

    bool IsOwnCollider(Collider collider)
    {
        foreach (var own in m_OwnColliders)
        {
            if (own == collider)
                return true;
        }
        return false;
    }

    // Pared más cercana a un punto (con los planos de pared de MR Utility Kit): posición pegada a ella y giro para que
    // el objeto quede de espaldas a la pared, mirando a la habitación.
    bool TryGetClosestWall(Vector3 from, float maxDistance, out Vector3 position, out Quaternion rotation, out MRUKAnchor wall)
    {
        position = from;
        rotation = transform.rotation;
        wall = null;
        var room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
        if (room == null)
            return false;

        var bestDistance = float.MaxValue;
        var bestPoint = Vector3.zero;
        var bestNormal = Vector3.zero;
        foreach (var anchor in room.Anchors)
        {
            if (anchor == null || !anchor.HasAnyLabel(k_WallLabels))
                continue;
            var distance = anchor.GetClosestSurfacePosition(from, out var point, out var normal, MRUKAnchor.ComponentType.Plane);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestPoint = point;
                bestNormal = normal;
                wall = anchor;
            }
        }
        if (wall == null || bestDistance > maxDistance)
            return false;

        // La normal tiene que apuntar hacia dentro de la habitación (hacia donde está el usuario).
        var normalOut = Vector3.ProjectOnPlane(bestNormal.sqrMagnitude > 1e-6f ? bestNormal : wall.transform.forward, Vector3.up);
        if (normalOut.sqrMagnitude < 1e-6f)
            return false;
        normalOut.Normalize();
        var head = Camera.main != null ? Camera.main.transform.position : from;
        if (Vector3.Dot(normalOut, head - bestPoint) < 0f)
            normalOut = -normalOut;

        position = bestPoint + normalOut * (Size.z * 0.5f + k_WallGap);
        rotation = Quaternion.LookRotation(normalOut, Vector3.up);
        return true;
    }

    // Pared que el usuario tiene delante (rayo horizontal desde la cabeza), a una altura cómoda.
    bool TryGetWallInFront(out Vector3 position, out Quaternion rotation, out MRUKAnchor wall)
    {
        position = transform.position;
        rotation = transform.rotation;
        wall = null;
        var camera = Camera.main;
        var room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
        if (camera == null || room == null)
            return false;

        var head = camera.transform.position;
        var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.forward;
        var floorY = RoomFurniture.Instance != null ? RoomFurniture.Instance.FloorY : 0f;
        var height = Mathf.Clamp(head.y - 0.2f, floorY + 0.8f, floorY + 1.8f);
        var origin = new Vector3(head.x, height, head.z);

        var from = origin + forward.normalized;
        if (room.Raycast(new Ray(origin, forward.normalized), 20f, new LabelFilter(k_WallLabels), out var hit, out _))
            from = hit.point;
        return TryGetClosestWall(from, float.MaxValue, out position, out rotation, out wall);
    }

    // ---------------------------------------------------------------- silueta mientras se arrastra

    void ShowPreview()
    {
        if (m_Preview == null)
            CreatePreview();
        var valid = TryGetTarget(out var position, out var rotation, out _);
        if (!valid)
        {
            position = transform.position;
            rotation = transform.rotation;
        }
        m_Preview.SetPositionAndRotation(position, rotation);
        m_Preview.localScale = Size * 1.02f;
        m_PreviewRenderer.sharedMaterial = valid ? s_ValidMaterial : s_InvalidMaterial;
        if (!m_Preview.gameObject.activeSelf)
            m_Preview.gameObject.SetActive(true);
    }

    void HidePreview()
    {
        if (m_Preview != null)
            m_Preview.gameObject.SetActive(false);
    }

    void CreatePreview()
    {
        if (s_ValidMaterial == null)
        {
            s_ValidMaterial = CreateTransparent(new Color(0.3f, 1f, 0.5f, 0.3f));
            s_InvalidMaterial = CreateTransparent(new Color(1f, 0.25f, 0.2f, 0.3f));
        }
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Silueta " + m_Name;
        DestroyImmediate(go.GetComponent<Collider>());
        m_PreviewRenderer = go.GetComponent<Renderer>();
        m_PreviewRenderer.shadowCastingMode = ShadowCastingMode.Off;
        m_Preview = go.transform;
        go.SetActive(false);
    }

    static Material CreateTransparent(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        material.SetColor("_BaseColor", color);
        return material;
    }
}
