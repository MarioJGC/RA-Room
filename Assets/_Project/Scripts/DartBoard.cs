using TMPro;
using UnityEngine;

/// <summary>
/// Diana: calcula los puntos de cada dardo que se clava, con las medidas y el orden de números reglamentarios
/// (20 arriba; anillo triple, doble, 25 y diana de 50), y los muestra encima con un aviso sonoro.
///
/// Va en el hijo "Modelo" de la diana (FurnitureModels la añade), cuyo espacio local está en metros con la cara
/// de la diana mirando a +Z.
/// </summary>
public class DartBoard : MonoBehaviour
{
    // Radios en metros (diana reglamentaria).
    public const float Bullseye = 0.00635f;
    public const float OuterBull = 0.0159f;
    public const float TripleInner = 0.099f;
    public const float TripleOuter = 0.107f;
    public const float DoubleInner = 0.162f;
    public const float DoubleOuter = 0.170f;

    // Números de los sectores, empezando arriba y en el sentido de las agujas del reloj (visto de frente).
    static readonly int[] s_Sectors = { 20, 1, 18, 4, 13, 6, 10, 15, 2, 17, 3, 19, 7, 16, 8, 11, 14, 9, 12, 5 };

    const float k_ShowTime = 2f;

    int m_Total;
    float m_LastHit = -10f;
    TextMeshPro m_Label;
    AudioSource m_Audio;

    /// <summary>Un dardo se ha clavado en <paramref name="worldPoint"/>. Devuelve los puntos.</summary>
    public int Hit(Vector3 worldPoint)
    {
        var local = transform.InverseTransformPoint(worldPoint);
        var points = Score(local.x, local.y, out var description);
        m_Total += points;
        m_LastHit = Time.time;
        Debug.Log("[RA Room] Diana: " + description + " → " + points + " puntos (total " + m_Total + ").");
        Show(points > 0 ? description + "  +" + points + "\nTotal " + m_Total : "Fuera\nTotal " + m_Total, points > 0);
        return points;
    }

    static int Score(float x, float y, out string description)
    {
        var r = Mathf.Sqrt(x * x + y * y);
        if (r <= Bullseye)
        {
            description = "¡Diana!";
            return 50;
        }
        if (r <= OuterBull)
        {
            description = "25";
            return 25;
        }
        if (r > DoubleOuter)
        {
            description = "Fuera";
            return 0;
        }
        // La diana mira a +Z, hacia el usuario: su derecha es la -X del objeto.
        var angle = Mathf.Atan2(-x, y) * Mathf.Rad2Deg;
        if (angle < 0f)
            angle += 360f;
        var sector = s_Sectors[Mathf.FloorToInt((angle + 9f) / 18f) % 20];
        if (r >= TripleInner && r <= TripleOuter)
        {
            description = "Triple " + sector;
            return sector * 3;
        }
        if (r >= DoubleInner)
        {
            description = "Doble " + sector;
            return sector * 2;
        }
        description = sector.ToString();
        return sector;
    }

    void Show(string text, bool scored)
    {
        if (m_Label == null)
        {
            var go = new GameObject("Puntos diana");
            m_Label = go.AddComponent<TextMeshPro>();
            m_Label.fontSize = 0.7f;
            m_Label.alignment = TextAlignmentOptions.Center;
            m_Label.textWrappingMode = TextWrappingModes.NoWrap;
            m_Label.outlineWidth = 0.2f;
            m_Label.outlineColor = Color.black;

            m_Audio = go.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f;
            m_Audio.minDistance = 1f;
            m_Audio.clip = CreateThud();
        }
        m_Label.text = text;
        m_Label.color = scored ? new Color(1f, 0.85f, 0.3f) : new Color(0.85f, 0.85f, 0.85f);
        m_Label.gameObject.SetActive(true);
        m_Audio.Play();
    }

    void LateUpdate()
    {
        if (m_Label == null || !m_Label.gameObject.activeSelf)
            return;
        if (Time.time - m_LastHit > k_ShowTime)
        {
            m_Label.gameObject.SetActive(false);
            return;
        }
        var position = transform.position + Vector3.up * 0.35f + transform.forward * 0.05f;
        var camera = Camera.main;
        var rotation = camera != null ? Quaternion.LookRotation(position - camera.transform.position, Vector3.up) : Quaternion.identity;
        m_Label.transform.SetPositionAndRotation(position, rotation);
    }

    void OnDestroy()
    {
        if (m_Label != null)
            Destroy(m_Label.gameObject);
    }

    // Golpe seco corto, como un dardo al clavarse.
    static AudioClip CreateThud()
    {
        const int rate = 44100;
        var samples = new float[rate * 80 / 1000];
        var random = new System.Random(7);
        for (var i = 0; i < samples.Length; i++)
        {
            var t = (float)i / rate;
            var noise = (float)(random.NextDouble() * 2.0 - 1.0);
            samples[i] = (noise * 0.5f + Mathf.Sin(2f * Mathf.PI * 180f * t)) * Mathf.Exp(-t * 60f) * 0.6f;
        }
        var clip = AudioClip.Create("Dardo", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
