using System;
using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEngine;

/// <summary>
/// Menú en la palma de la mano izquierda.
///
/// Al girar la palma izquierda hacia arriba aparece, encima de la mano, un panel con dos columnas:
///  - Catálogo: un botón por cada objeto. Al pulsarlo, el objeto aparece delante del usuario y queda seleccionado.
///  - Objeto: edita el objeto seleccionado (el último que se ha cogido o creado, marcado con un rombo encima):
///    colores, acabado (mate, brillante, metálico), duplicar y borrar; y reiniciar toda la decoración.
///
/// Los botones se pulsan con el dedo índice de la otra mano: son botones "poke" del Interaction SDK de Meta
/// (PokeInteractable), los mismos que usan sus menús, así que los detecta el rig de manos de la escena y el dedo
/// virtual se detiene en la superficie del botón.
///
/// La palma hacia arriba sin pellizcar no choca con el gesto del sistema de Meta (ese es pellizcar con la palma
/// mirando a la cara), así que el menú se abre sin abrir el menú de Meta.
///
/// Se crea solo al cargar la escena (no hace falta añadirlo a mano).
/// </summary>
public class HandMenu : MonoBehaviour
{
    const float k_ShowDot = 0.55f;          // palma hacia arriba para abrir (1 = exactamente arriba)
    const float k_HideDot = 0.35f;          // por debajo de esto se cierra (histéresis para que no parpadee)
    const float k_HideDelayTurned = 0.1f;   // segundos antes de cerrar si la palma ya no mira arriba
    const float k_HideDelayLost = 0.5f;     // segundos antes de cerrar si se pierde la mano un instante
    const float k_AbovePalm = 0.05f;        // hueco entre la palma y el borde inferior del panel
    const float k_ColumnWidth = 0.14f;
    const float k_ButtonHeight = 0.036f;
    const float k_ButtonDepth = 0.01f;
    const float k_Gap = 0.006f;
    const float k_TitleHeight = 0.03f;
    const float k_StatusHeight = 0.025f;
    const int k_Rows = 7;
    const int k_SwatchesPerRow = 3;
    const float k_PressCooldown = 0.4f;
    const float k_FreezeDepth = 0.06f;      // el panel se queda quieto con el índice a menos de esto delante...
    const float k_FreezeMargin = 0.02f;     // ...y dentro del panel (con este margen)
    const float k_MaxFreezeDrift = 0.12f;   // si la palma se aleja más que esto, el panel la sigue igualmente
    const float k_FollowSpeed = 25f;        // suavizado al seguir la palma (más alto = menos retraso)

    static readonly Color s_PanelColor = new Color(0.08f, 0.1f, 0.14f, 1f);
    static readonly Color s_ButtonColor = new Color(0.2f, 0.45f, 0.7f, 1f);
    static readonly Color s_ActionColor = new Color(0.25f, 0.35f, 0.5f, 1f);
    static readonly Color s_DangerColor = new Color(0.6f, 0.22f, 0.22f, 1f);
    static readonly Color s_DisabledColor = new Color(0.22f, 0.24f, 0.27f, 1f);
    static readonly Color s_ButtonHoverColor = new Color(0.3f, 0.6f, 0.9f, 1f);
    static readonly Color s_ButtonPressedColor = new Color(0.35f, 0.85f, 1f, 1f);

    class Button
    {
        public Renderer Face;
        public TextMeshPro Label;
        public PokeInteractable Poke;
        public Material Normal;
        public bool KeepColorOnHover;       // muestras de color: no cambian de color al acercar el dedo
        public bool NeedsSelection;         // se ve apagado si no hay ningún objeto seleccionado
        public Action OnPress;
    }

    readonly List<Button> m_Buttons = new List<Button>();
    Transform m_Panel;
    float m_PanelHeight;
    float m_PanelWidth;
    TextMeshPro m_Status;
    TextMeshPro m_ObjectTitle;
    Button m_FinishButton;
    Button m_OcclusionButton;
    Material m_PanelMaterial;
    Material m_ButtonHoverMaterial;
    Material m_ButtonPressedMaterial;
    Material m_DisabledMaterial;
    AudioSource m_Click;
    TextMeshPro m_Hint;
    bool m_HintDone;

    Hand[] m_Hands = new Hand[0];
    float m_NextHandSearch;
    bool m_Open;
    bool m_JustOpened;
    float m_LastPalmUp;
    float m_LastPress = -10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<HandMenu>() == null)
            new GameObject("RA Room Hand Menu").AddComponent<HandMenu>();
    }

    void Start()
    {
        BuildPanel();
        m_Panel.gameObject.SetActive(false);
        BuildHint();

        var pokers = FindObjectsByType<PokeInteractor>(FindObjectsInactive.Include);
        if (pokers.Length == 0)
            Debug.LogWarning("[RA Room] Menú: no hay ningún PokeInteractor en la escena; los botones no se podrán pulsar. "
                + "Comprueba que está el rig de manos de Meta (Building Block 'Interactions Rig').");
        else
            Debug.Log("[RA Room] Menú: " + pokers.Length + " dedos pueden pulsar los botones.");
    }

    void Update()
    {
        if (Time.unscaledTime >= m_NextHandSearch)
        {
            m_Hands = FindObjectsByType<Hand>(FindObjectsInactive.Exclude);
            m_NextHandSearch = Time.unscaledTime + 2f;
        }

        var left = FindHand(Handedness.Left);
        var right = FindHand(Handedness.Right);
        var head = Camera.main != null ? Camera.main.transform : null;

        // Abrir/cerrar según hacia dónde mira la palma izquierda. Si la mano se ve y la palma ya no mira arriba, se
        // cierra casi al momento; si se pierde el seguimiento un instante, se espera un poco antes de cerrar.
        var palmUp = false;
        var tracked = false;
        Vector3 palmCenter = default;
        if (left != null && head != null && TryGetPalm(left, out var palmNormal, out palmCenter))
        {
            tracked = true;
            var dot = Vector3.Dot(palmNormal, Vector3.up);
            palmUp = m_Open ? dot > k_HideDot : dot > k_ShowDot;
        }
        if (palmUp)
            m_LastPalmUp = Time.unscaledTime;
        var hideDelay = tracked ? k_HideDelayTurned : k_HideDelayLost;
        var open = palmUp || (m_Open && Time.unscaledTime - m_LastPalmUp < hideDelay);
        UpdateHint(head);
        if (open != m_Open)
        {
            m_Open = open;
            if (open)
                m_HintDone = true;
            m_Panel.gameObject.SetActive(open);
            m_JustOpened = open;
            if (open)
                SetStatus(RoomFurniture.Instance != null && RoomFurniture.Instance.Ready
                    ? "Pulsa con el índice" : "Esperando a la habitación...");
        }
        if (!m_Open)
            return;

        RefreshObjectColumn();

        // El panel flota encima de la palma, de cara a los ojos, y la sigue con un suavizado corto. Solo se queda quieto
        // mientras el índice derecho está justo delante de los botones (a punto de pulsar) y la palma no se ha alejado.
        // El borde inferior queda por encima de la palma para que la mano no tape la última fila.
        var target = palmCenter + Vector3.up * (k_AbovePalm + m_PanelHeight * 0.5f);
        var aboutToPress = !m_JustOpened && FingerAboutToPress(right)
            && Vector3.Distance(target, m_Panel.position) < k_MaxFreezeDrift;
        if (palmUp && !aboutToPress)
        {
            var follow = m_JustOpened ? 1f : 1f - Mathf.Exp(-k_FollowSpeed * Time.unscaledDeltaTime);
            var position = Vector3.Lerp(m_Panel.position, target, follow);
            var toPanel = position - head.position;
            if (toPanel.sqrMagnitude > 1e-4f)
                m_Panel.SetPositionAndRotation(position, Quaternion.LookRotation(toPanel.normalized, Vector3.up));
        }
        m_JustOpened = false;
    }

    // ---------------------------------------------------------------- instrucciones al empezar

    // Texto flotante delante del usuario con lo básico; desaparece la primera vez que se abre el menú.
    void BuildHint()
    {
        var go = new GameObject("Instrucciones");
        go.transform.SetParent(transform, false);
        m_Hint = go.AddComponent<TextMeshPro>();
        m_Hint.text = "<b>RA Room</b>\n"
            + "Gira la <b>palma izquierda hacia arriba</b> para abrir el menú\n"
            + "y pulsa los botones con el <b>índice derecho</b>.\n"
            + "<size=70%>Coge los objetos con la mano · con las dos manos, cambia su tamaño</size>";
        m_Hint.fontSize = 0.35f;
        m_Hint.alignment = TextAlignmentOptions.Center;
        m_Hint.textWrappingMode = TextWrappingModes.NoWrap;
        m_Hint.color = Color.white;
        m_Hint.outlineWidth = 0.15f;
        m_Hint.outlineColor = new Color(0f, 0f, 0f, 0.8f);
        m_Hint.rectTransform.sizeDelta = new Vector2(1.2f, 0.4f);
        go.SetActive(false);
    }

    // Sigue la mirada con suavidad, a 1,2 m y algo por debajo de los ojos.
    void UpdateHint(Transform head)
    {
        if (m_Hint == null)
            return;
        var show = !m_HintDone && head != null;
        if (m_Hint.gameObject.activeSelf != show)
            m_Hint.gameObject.SetActive(show);
        if (!show)
            return;
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f)
            return;
        var target = head.position + forward.normalized * 1.2f + Vector3.down * 0.15f;
        var t = m_Hint.transform;
        var first = t.position == Vector3.zero;
        t.position = first ? target : Vector3.Lerp(t.position, target, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
        t.rotation = Quaternion.LookRotation(t.position - head.position, Vector3.up);
    }

    // Título de la columna "Objeto", acabado actual y botones apagados si no hay nada seleccionado.
    void RefreshObjectColumn()
    {
        var furniture = RoomFurniture.Instance;
        var selected = furniture != null ? furniture.SelectedName : null;
        var title = selected != null ? selected : "Coge un objeto";
        if (m_ObjectTitle.text != title)
            m_ObjectTitle.text = title;
        var finish = selected != null ? "Acabado: " + furniture.SelectedFinishName : "Acabado";
        if (m_FinishButton.Label.text != finish)
            m_FinishButton.Label.text = finish;

        foreach (var button in m_Buttons)
        {
            if (!button.NeedsSelection || button.Poke.State != InteractableState.Normal)
                continue;
            var material = selected != null ? button.Normal : m_DisabledMaterial;
            if (button.Face.sharedMaterial != material)
                button.Face.sharedMaterial = material;
        }
    }

    // El índice derecho está delante de la cara de los botones (lado del usuario, z negativa), cerca y dentro del panel.
    bool FingerAboutToPress(Hand right)
    {
        if (right == null || !right.GetJointPose(HandJointId.HandIndexTip, out var tip))
            return false;
        var p = m_Panel.InverseTransformPoint(tip.position);
        return Mathf.Abs(p.x) < m_PanelWidth * 0.5f + k_FreezeMargin
            && Mathf.Abs(p.y) < m_PanelHeight * 0.5f + k_FreezeMargin
            && p.z > -k_FreezeDepth && p.z < k_FreezeMargin;
    }

    void OnButtonState(Button button, InteractableStateChangeArgs args)
    {
        var enabled = !button.NeedsSelection || (RoomFurniture.Instance != null && RoomFurniture.Instance.SelectedName != null);
        var normal = enabled ? button.Normal : m_DisabledMaterial;
        button.Face.sharedMaterial = args.NewState == InteractableState.Select ? m_ButtonPressedMaterial
            : args.NewState == InteractableState.Hover && !button.KeepColorOnHover ? m_ButtonHoverMaterial : normal;

        if (args.NewState != InteractableState.Select || Time.unscaledTime - m_LastPress < k_PressCooldown)
            return;
        m_LastPress = Time.unscaledTime;
        if (m_Click != null)
            m_Click.Play();
        button.OnPress?.Invoke();
    }

    // ---------------------------------------------------------------- acciones

    void SpawnFromCatalog(int typeIndex)
    {
        var furniture = RoomFurniture.Instance;
        var head = Camera.main != null ? Camera.main.transform : null;
        if (furniture == null || !furniture.Ready || head == null)
        {
            SetStatus("Esperando a la habitación...");
            return;
        }

        // Delante del usuario, a una distancia que depende del tamaño para que no aparezca encima de él.
        var type = RoomFurniture.Catalog[typeIndex];
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.forward;
        forward.Normalize();
        var distance = 0.6f + Mathf.Max(type.Size.x, type.Size.z) * 0.5f;
        var spawnPoint = head.position + forward * distance + Vector3.down * 0.5f;
        var body = furniture.Spawn(typeIndex, spawnPoint, -forward);
        SetStatus(body != null ? "Añadido: " + type.Name : "No se ha podido crear " + type.Name);
    }

    void SetColor(int paletteIndex)
    {
        var furniture = RoomFurniture.Instance;
        var entry = RoomFurniture.Palette[paletteIndex];
        SetStatus(furniture != null && furniture.SetSelectedColor(entry.Color) ? "Color: " + entry.Name : "Coge un objeto primero");
    }

    void CycleFinish()
    {
        var finish = RoomFurniture.Instance != null ? RoomFurniture.Instance.CycleSelectedFinish() : null;
        SetStatus(finish != null ? "Acabado: " + finish : "Coge un objeto primero");
    }

    void Duplicate()
    {
        var furniture = RoomFurniture.Instance;
        var name = furniture != null ? furniture.SelectedName : null;
        SetStatus(furniture != null && furniture.DuplicateSelected() ? "Duplicado: " + name : "Coge un objeto primero");
    }

    void Delete()
    {
        var furniture = RoomFurniture.Instance;
        var name = furniture != null ? furniture.SelectedName : null;
        SetStatus(furniture != null && furniture.DeleteSelected() ? "Borrado: " + name : "Coge un objeto primero");
    }

    void ResetAll()
    {
        var furniture = RoomFurniture.Instance;
        if (furniture == null)
            return;
        var count = furniture.Count;
        furniture.ResetAll();
        SetStatus(count > 0 ? "Decoración reiniciada" : "No hay nada que quitar");
    }

    void ToggleOcclusion()
    {
        var occlusion = OcclusionController.Instance;
        if (occlusion == null)
        {
            SetStatus("Oclusión no disponible");
            return;
        }
        var on = occlusion.Toggle();
        m_OcclusionButton.Label.text = OcclusionText();
        SetStatus(!on ? "Oclusión desactivada"
            : occlusion.Ready ? "Oclusión activada" : "Oclusión activada (aún sin malla)");
    }

    static string OcclusionText()
    {
        var occlusion = OcclusionController.Instance;
        return "Oclusión: " + (occlusion == null || occlusion.Enabled ? "Sí" : "No");
    }

    void SetStatus(string text)
    {
        if (m_Status != null)
            m_Status.text = text;
    }

    // ---------------------------------------------------------------- manos

    Hand FindHand(Handedness handedness)
    {
        // Hay varias copias de cada mano en el rig de Meta (datos originales, filtrados, sintéticos): la primera con
        // seguimiento de confianza alta y, si no hay, cualquiera con datos válidos (al juntar las manos baja la confianza).
        Hand fallback = null;
        foreach (var hand in m_Hands)
        {
            if (hand == null || hand.Handedness != handedness || !hand.IsTrackedDataValid)
                continue;
            if (hand.IsHighConfidence)
                return hand;
            if (fallback == null)
                fallback = hand;
        }
        return fallback;
    }

    // Normal de la palma (hacia fuera de la palma) a partir de la muñeca y los nudillos del índice y del meñique.
    static bool TryGetPalm(Hand hand, out Vector3 normal, out Vector3 center)
    {
        normal = Vector3.zero;
        center = Vector3.zero;
        if (!hand.GetJointPose(HandJointId.HandWristRoot, out var wrist)
            || !hand.GetJointPose(HandJointId.HandIndex1, out var index)
            || !hand.GetJointPose(HandJointId.HandPinky1, out var pinky))
            return false;

        var cross = Vector3.Cross(index.position - wrist.position, pinky.position - wrist.position);
        if (cross.sqrMagnitude < 1e-8f)
            return false;
        // En la mano derecha el producto vectorial sale por el dorso; en la izquierda, por la palma.
        normal = (hand.Handedness == Handedness.Right ? -cross : cross).normalized;
        center = (wrist.position + index.position + pinky.position) / 3f;
        return true;
    }

    // ---------------------------------------------------------------- construcción del panel

    void BuildPanel()
    {
        m_PanelMaterial = CreateMaterial(s_PanelColor);
        m_ButtonHoverMaterial = CreateMaterial(s_ButtonHoverColor);
        m_ButtonPressedMaterial = CreateMaterial(s_ButtonPressedColor);
        m_DisabledMaterial = CreateMaterial(s_DisabledColor);
        var catalogMaterial = CreateMaterial(s_ButtonColor);
        var actionMaterial = CreateMaterial(s_ActionColor);
        var dangerMaterial = CreateMaterial(s_DangerColor);

        m_Panel = new GameObject("Menú de la palma").transform;
        m_Panel.SetParent(transform, false);

        // Clic corto al pulsar, para saber que el botón ha respondido.
        m_Click = m_Panel.gameObject.AddComponent<AudioSource>();
        m_Click.playOnAwake = false;
        m_Click.spatialBlend = 1f;
        m_Click.minDistance = 0.5f;
        m_Click.clip = CreateClickClip();

        var rowStep = k_ButtonHeight + k_Gap;
        m_PanelHeight = k_TitleHeight + k_Rows * rowStep + k_StatusHeight + k_Gap;
        m_PanelWidth = 2f * k_ColumnWidth + 3f * k_Gap;
        var top = m_PanelHeight * 0.5f;
        var leftX = -(k_ColumnWidth + k_Gap) * 0.5f;
        var rightX = (k_ColumnWidth + k_Gap) * 0.5f;
        float RowY(int row) => top - k_TitleHeight - k_Gap * 0.5f - rowStep * row - k_ButtonHeight * 0.5f;

        // Fondo un poco por detrás de los botones (z positiva = lejos del usuario).
        var background = CreateBox("Fondo", m_Panel, m_PanelMaterial);
        background.localScale = new Vector3(m_PanelWidth, m_PanelHeight, 0.004f);
        background.localPosition = new Vector3(0f, 0f, 0.008f);

        // Columna izquierda: catálogo, dos objetos por fila (la última fila es para la oclusión).
        CreateLabel("Título catálogo", "Catálogo", new Vector3(leftX, top - k_TitleHeight * 0.5f, -0.001f), 0.16f, Color.white, k_ColumnWidth);
        var catalogWidth = (k_ColumnWidth - k_Gap) * 0.5f;
        for (var i = 0; i < RoomFurniture.Catalog.Length && i < (k_Rows - 1) * 2; i++)
        {
            var typeIndex = i;
            var x = leftX - k_ColumnWidth * 0.5f + catalogWidth * 0.5f + (i % 2) * (catalogWidth + k_Gap);
            AddButton(RoomFurniture.Catalog[i].Name, new Vector3(x, RowY(i / 2), 0f), catalogWidth, catalogMaterial,
                () => SpawnFromCatalog(typeIndex), 0.12f);
        }

        // Columna derecha: objeto seleccionado.
        m_ObjectTitle = CreateLabel("Título objeto", "", new Vector3(rightX, top - k_TitleHeight * 0.5f, -0.001f), 0.16f,
            new Color(0.55f, 0.9f, 1f), k_ColumnWidth);

        // Filas 0 y 1: muestras de color.
        var swatchWidth = (k_ColumnWidth - (k_SwatchesPerRow - 1) * k_Gap) / k_SwatchesPerRow;
        for (var i = 0; i < RoomFurniture.Palette.Length; i++)
        {
            var paletteIndex = i;
            var row = i / k_SwatchesPerRow;
            var column = i % k_SwatchesPerRow;
            var x = rightX - k_ColumnWidth * 0.5f + swatchWidth * 0.5f + column * (swatchWidth + k_Gap);
            var swatch = AddButton("", new Vector3(x, RowY(row), 0f), swatchWidth, CreateMaterial(RoomFurniture.Palette[i].Color),
                () => SetColor(paletteIndex));
            swatch.KeepColorOnHover = true;
            swatch.NeedsSelection = true;
        }

        m_FinishButton = AddButton("Acabado", new Vector3(rightX, RowY(2), 0f), k_ColumnWidth, actionMaterial, CycleFinish);
        m_FinishButton.NeedsSelection = true;
        AddButton("Duplicar", new Vector3(rightX, RowY(3), 0f), k_ColumnWidth, actionMaterial, Duplicate).NeedsSelection = true;
        AddButton("Borrar", new Vector3(rightX, RowY(4), 0f), k_ColumnWidth, dangerMaterial, Delete).NeedsSelection = true;
        AddButton("Reiniciar todo", new Vector3(rightX, RowY(5), 0f), k_ColumnWidth, dangerMaterial, ResetAll);

        // Última fila de la columna izquierda: activar/desactivar la oclusión para comparar.
        m_OcclusionButton = AddButton(OcclusionText(), new Vector3(leftX, RowY(k_Rows - 1), 0f), k_ColumnWidth, actionMaterial,
            ToggleOcclusion);

        m_Status = CreateLabel("Estado", "", new Vector3(0f, -top + k_StatusHeight * 0.5f, -0.001f), 0.1f,
            new Color(0.75f, 0.85f, 0.95f), m_PanelWidth);
    }

    Button AddButton(string text, Vector3 localPosition, float width, Material material, Action onPress, float fontSize = 0.14f)
    {
        var root = CreateBox("Botón " + text, m_Panel, material);
        root.localScale = new Vector3(width, k_ButtonHeight, k_ButtonDepth);
        root.localPosition = localPosition;
        var label = CreateLabel("Texto " + text, text, localPosition + new Vector3(0f, 0f, -k_ButtonDepth * 0.5f - 0.001f),
            fontSize, Color.white, width);

        var button = new Button { Face = root.GetComponent<Renderer>(), Label = label, Normal = material, OnPress = onPress };
        button.Poke = CreatePokeSurface(root);
        button.Poke.WhenStateChanged += args => OnButtonState(button, args);
        m_Buttons.Add(button);
        return button;
    }

    // Botón "poke" del Interaction SDK: un plano en la cara delantera del botón (la que mira al usuario, -Z), recortado
    // al tamaño del botón. Los PokeInteractor de las manos del rig lo detectan solos.
    static PokeInteractable CreatePokeSurface(Transform buttonRoot)
    {
        var go = new GameObject("Poke");
        go.SetActive(false);   // se configura todo antes de que se inicien los componentes
        go.transform.SetParent(buttonRoot, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.5f);

        var plane = go.AddComponent<PlaneSurface>();
        plane.InjectAllPlaneSurface(PlaneSurface.NormalFacing.Backward, false);
        var clipper = go.AddComponent<BoundsClipper>();
        clipper.Size = Vector3.one;   // en el espacio del botón: toda su cara
        var surface = go.AddComponent<ClippedPlaneSurface>();
        surface.InjectAllClippedPlaneSurface(plane, new IBoundsClipper[] { clipper });
        var poke = go.AddComponent<PokeInteractable>();
        poke.InjectAllPokeInteractable(surface);

        go.SetActive(true);
        return poke;
    }

    static Transform CreateBox(string name, Transform parent, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        // Sin collider: el menú no debe chocar con los muebles ni con las manos.
        DestroyImmediate(go.GetComponent<Collider>());
        var renderer = go.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    TextMeshPro CreateLabel(string name, string text, Vector3 localPosition, float fontSize, Color color, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(m_Panel, false);
        go.transform.localPosition = localPosition;
        var label = go.AddComponent<TextMeshPro>();
        label.text = text;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = new Vector2(width, k_ButtonHeight);
        return label;
    }

    static AudioClip CreateClickClip()
    {
        const int rate = 44100;
        var samples = new float[rate * 40 / 1000];   // 40 ms
        for (var i = 0; i < samples.Length; i++)
        {
            var t = (float)i / rate;
            samples[i] = Mathf.Sin(2f * Mathf.PI * 1400f * t) * Mathf.Exp(-t * 120f) * 0.6f;
        }
        var clip = AudioClip.Create("Clic", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    static Material CreateMaterial(Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Lit");
        var material = new Material(shader);
        material.SetColor("_BaseColor", color);
        material.color = color;
        return material;
    }
}
