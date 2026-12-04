using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Oclusión de los muebles virtuales con la malla 3D de la habitación.
///
/// El visor escanea la habitación y genera una malla con la forma de las paredes y de los muebles reales (la misma que
/// se usa para las colisiones). Aquí esa malla se dibuja otra vez, invisible, antes que los muebles virtuales
/// (shader RARoom/RoomMeshOccluder): si una mesa real queda entre el usuario y el sofá virtual, la mesa tapa la parte
/// del sofá que hay detrás, y al moverse a un lado esa parte vuelve a verse.
///
/// Se probó con la profundidad en tiempo real del visor (Depth API), pero por Link obliga a activar la sesión de
/// OpenXR de Unity, que se pelea con MR Utility Kit por la posición del mundo (la habitación se desplazaba) y bajaba
/// mucho los FPS. Con la malla, lo que no estaba en el escaneo (las manos, una persona que pasa) no tapa los muebles.
///
/// El menú de la palma tiene un botón para activarla y desactivarla y comparar.
///
/// Se crea solo al cargar la escena (no hace falta añadirlo a mano).
/// </summary>
public class OcclusionController : MonoBehaviour
{
    const string k_RoomMeshShader = "RARoom/RoomMeshGrid";
    const string k_OccluderShader = "RARoom/RoomMeshOccluder";
    const float k_SearchInterval = 2f;   // la malla puede llegar o rehacerse después de cargar la escena

    public static OcclusionController Instance { get; private set; }

    readonly Dictionary<MeshFilter, MeshRenderer> m_Occluders = new Dictionary<MeshFilter, MeshRenderer>();
    Material m_Material;
    bool m_Enabled = true;

    /// <summary>La oclusión está activada.</summary>
    public bool Enabled => m_Enabled;

    /// <summary>Ya hay malla de la habitación con la que ocultar.</summary>
    public bool Ready => m_Occluders.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<OcclusionController>() == null)
            new GameObject("RA Room Occlusion").AddComponent<OcclusionController>();
    }

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    IEnumerator Start()
    {
        var shader = Shader.Find(k_OccluderShader);
        if (shader == null)
        {
            Debug.LogWarning("[RA Room] Oclusión: no se encuentra el shader " + k_OccluderShader + "; no habrá oclusión.");
            yield break;
        }
        m_Material = new Material(shader) { name = "RA Room Oclusor" };

        var logged = false;
        while (true)
        {
            AddOccluders();
            if (!logged && Ready)
            {
                logged = true;
                Debug.Log("[RA Room] Oclusión: malla de la habitación lista para ocultar los muebles (" + m_Occluders.Count
                    + " partes); oclusión " + (m_Enabled ? "activada" : "desactivada") + ".");
            }
            yield return new WaitForSeconds(k_SearchInterval);
        }
    }

    // Busca las mallas que dibuja Effect Mesh con la rejilla de la habitación y les pone al lado un oclusor invisible.
    void AddOccluders()
    {
        foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            var material = renderer.sharedMaterial;
            if (material == null || material.shader == null || material.shader.name != k_RoomMeshShader)
                continue;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || m_Occluders.ContainsKey(filter))
                continue;

            var go = new GameObject("Oclusor");
            go.transform.SetParent(renderer.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var occluder = go.AddComponent<MeshRenderer>();
            occluder.sharedMaterial = m_Material;
            occluder.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            occluder.receiveShadows = false;
            occluder.enabled = m_Enabled;
            m_Occluders[filter] = occluder;
        }
    }

    /// <summary>Activa o desactiva la oclusión. Devuelve el nuevo estado.</summary>
    public bool Toggle()
    {
        m_Enabled = !m_Enabled;
        foreach (var occluder in m_Occluders.Values)
        {
            if (occluder != null)
                occluder.enabled = m_Enabled;
        }
        Debug.Log("[RA Room] Oclusión: " + (m_Enabled ? "activada" : "desactivada") + ".");
        return m_Enabled;
    }
}
