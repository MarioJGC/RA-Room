using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Solo en el Editor (Link + Play): evita que los mensajes repetidos del plugin de Meta llenen la consola.
///
/// Con la app en "solo manos" no hay mandos, y el SDK de Meta intenta leer la vibración de los mandos en cada frame:
/// falla y lo escribe en la consola (con su traza) decenas de veces por segundo. Eso hunde los FPS en el Editor.
/// Este filtro sustituye el registro de mensajes del plugin por uno que escribe cada mensaje distinto una sola vez.
/// En las gafas (build) no hace nada: allí esos mensajes no van a la consola de Unity.
///
/// Se crea solo al cargar la escena (no hace falta añadirlo a mano).
/// </summary>
public class OVRLogFilter : MonoBehaviour
{
#if UNITY_EDITOR
    const int k_MaxDistinct = 300;

    static readonly HashSet<string> s_Seen = new HashSet<string>();
    static readonly OVRPlugin.LogCallback2DelegateType s_Callback = Filter;   // referencia fija para el código nativo

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<OVRLogFilter>() == null)
            new GameObject("RA Room Log Filter").AddComponent<OVRLogFilter>();
    }

    IEnumerator Start()
    {
        // OVRManager registra su propio registro al iniciarse: se sustituye después, y otra vez al poco por si acaso.
        Install();
        yield return new WaitForSeconds(1f);
        Install();
    }

    void OnDestroy() => OVRPlugin.SetLogCallback2(null);

    static void Install()
    {
        lock (s_Seen)
            s_Seen.Clear();
        OVRPlugin.SetLogCallback2(s_Callback);
    }

    [AOT.MonoPInvokeCallback(typeof(OVRPlugin.LogCallback2DelegateType))]
    static void Filter(OVRPlugin.LogLevel logLevel, IntPtr message, int size)
    {
        var text = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(message, size);
        lock (s_Seen)
        {
            if (s_Seen.Count >= k_MaxDistinct || !s_Seen.Add(text))
                return;
        }
        const string note = " (las repeticiones de este mensaje no se muestran)";
        if (logLevel <= OVRPlugin.LogLevel.Info)
            Debug.Log("[OVRPlugin] " + text + note);
        else
            Debug.LogWarning("[OVRPlugin] " + text + note);
    }
#endif
}
