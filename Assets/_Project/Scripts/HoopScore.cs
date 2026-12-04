using TMPro;
using UnityEngine;

/// <summary>
/// Detector de canasta: un trigger justo por debajo del aro (lo crea FurnitureModels con la canasta). Cuando la pelota
/// lo atraviesa cayendo (no llevándola con la mano), cuenta una canasta: suena un aviso y encima del aro aparece
/// "¡Canasta!" con el número de canastas.
/// </summary>
public class HoopScore : MonoBehaviour
{
    const float k_Cooldown = 1f;          // una sola canasta por tiro aunque la pelota toque el detector varias veces
    const float k_MinFallSpeed = 0.3f;    // m/s hacia abajo: tiene que entrar por arriba
    const float k_ShowTime = 1.5f;

    int m_Score;
    float m_LastScore = -10f;
    TextMeshPro m_Label;
    AudioSource m_Audio;

    void OnTriggerEnter(Collider other)
    {
        if (other.isTrigger)
            return;
        var body = other.attachedRigidbody;
        if (body == null || body.isKinematic || body.linearVelocity.y > -k_MinFallSpeed)
            return;
        var placement = body.GetComponent<FurniturePlacement>();
        if (placement == null || placement.Rule != PlacementRule.Free)
            return;
        if (Time.time - m_LastScore < k_Cooldown)
            return;

        m_LastScore = Time.time;
        m_Score++;
        Debug.Log("[RA Room] Canasta: ¡canasta! (" + m_Score + ").");
        ShowFeedback();
    }

    void ShowFeedback()
    {
        if (m_Label == null)
        {
            var go = new GameObject("Texto canasta");
            m_Label = go.AddComponent<TextMeshPro>();
            m_Label.fontSize = 1f;
            m_Label.alignment = TextAlignmentOptions.Center;
            m_Label.textWrappingMode = TextWrappingModes.NoWrap;
            m_Label.color = new Color(1f, 0.75f, 0.2f);
            m_Label.outlineWidth = 0.2f;
            m_Label.outlineColor = Color.black;

            m_Audio = go.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f;
            m_Audio.minDistance = 1f;
            m_Audio.clip = CreateChime();
        }
        m_Label.text = "¡Canasta!  " + m_Score;
        m_Label.gameObject.SetActive(true);
        m_Audio.Play();
    }

    void LateUpdate()
    {
        if (m_Label == null || !m_Label.gameObject.activeSelf)
            return;
        if (Time.time - m_LastScore > k_ShowTime)
        {
            m_Label.gameObject.SetActive(false);
            return;
        }
        // Encima del aro, sube un poco mientras se ve y mira al usuario.
        var rise = (Time.time - m_LastScore) * 0.1f;
        var position = transform.position + Vector3.up * (0.45f + rise);
        var camera = Camera.main;
        var rotation = camera != null ? Quaternion.LookRotation(position - camera.transform.position, Vector3.up) : Quaternion.identity;
        m_Label.transform.SetPositionAndRotation(position, rotation);
    }

    void OnDestroy()
    {
        if (m_Label != null)
            Destroy(m_Label.gameObject);
    }

    // Dos notas cortas que suben (como un "ding-ding").
    static AudioClip CreateChime()
    {
        const int rate = 44100;
        const float note = 0.15f;
        var samples = new float[(int)(rate * note * 2f)];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = (float)i / rate;
            var second = t >= note;
            var local = second ? t - note : t;
            var frequency = second ? 1318.5f : 987.8f;
            samples[i] = Mathf.Sin(2f * Mathf.PI * frequency * local) * Mathf.Exp(-local * 12f) * 0.5f;
        }
        var clip = AudioClip.Create("Canasta", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
