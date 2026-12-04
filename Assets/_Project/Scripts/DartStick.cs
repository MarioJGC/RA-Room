using Oculus.Interaction;
using UnityEngine;

/// <summary>
/// Dardo: aparece flotando delante del usuario (no cae al suelo hasta que se coge), vuela con la punta por delante
/// y, si choca con la diana con suficiente velocidad, se queda clavado y la diana cuenta los puntos. Al volver a
/// cogerlo se despega.
///
/// RoomFurniture lo añade a cada dardo al crearlo.
/// </summary>
public class DartStick : MonoBehaviour
{
    const float k_MinStickSpeed = 1.2f;   // m/s: más despacio, rebota y cae
    const float k_AlignSpeed = 1.5f;      // por encima de esta velocidad, la punta sigue la trayectoria
    const float k_TipDepth = 0.025f;      // cuánto se clava la punta

    Rigidbody m_Body;
    Grabbable m_Grabbable;
    Collider[] m_Colliders;
    Collider m_StuckIn;
    bool m_Frozen;
    float m_Length = 0.16f;

    public void Init(float length) => m_Length = length;

    void Start()
    {
        m_Body = GetComponent<Rigidbody>();
        m_Grabbable = GetComponent<Grabbable>();
        m_Colliders = GetComponentsInChildren<Collider>(true);
        Freeze();
    }

    void LateUpdate()
    {
        if (m_Frozen && m_Grabbable != null && m_Grabbable.SelectingPointsCount > 0)
            Unfreeze();
    }

    void FixedUpdate()
    {
        if (m_Frozen || m_Body == null || m_Body.isKinematic)
            return;
        var velocity = m_Body.linearVelocity;
        if (velocity.sqrMagnitude > k_AlignSpeed * k_AlignSpeed)
            m_Body.MoveRotation(Quaternion.LookRotation(velocity));
    }

    void OnCollisionEnter(Collision collision)
    {
        if (m_Frozen || m_Body == null || m_Body.isKinematic)
            return;
        var other = collision.collider;
        var board = other.attachedRigidbody != null ? other.attachedRigidbody.GetComponentInChildren<DartBoard>() : null;
        if (board == null || collision.relativeVelocity.magnitude < k_MinStickSpeed || collision.contactCount == 0)
            return;

        // Clavado: la punta un poco dentro de la diana, con la inclinación con la que llegó.
        var point = collision.GetContact(0).point;
        var forward = m_Body.linearVelocity.sqrMagnitude > 0.01f ? m_Body.linearVelocity.normalized : transform.forward;
        if (Vector3.Dot(forward, -board.transform.forward) < 0.2f)
            forward = -board.transform.forward;
        var rotation = Quaternion.LookRotation(forward);
        var position = point - forward * (m_Length * 0.5f - k_TipDepth);
        Freeze();
        transform.SetPositionAndRotation(position, rotation);
        m_Body.position = position;
        m_Body.rotation = rotation;
        m_StuckIn = other;
        SetIgnore(other, true);
        board.Hit(point);
    }

    void Freeze()
    {
        if (m_Body == null)
            return;
        m_Frozen = true;
        if (!m_Body.isKinematic)
        {
            m_Body.linearVelocity = Vector3.zero;
            m_Body.angularVelocity = Vector3.zero;
        }
        m_Body.useGravity = false;
        m_Body.constraints = RigidbodyConstraints.FreezeAll;
    }

    void Unfreeze()
    {
        m_Frozen = false;
        m_Body.constraints = RigidbodyConstraints.None;
        m_Body.useGravity = true;
        if (m_StuckIn != null)
            SetIgnore(m_StuckIn, false);
        m_StuckIn = null;
    }

    void SetIgnore(Collider other, bool ignore)
    {
        foreach (var own in m_Colliders)
        {
            if (own != null && other != null)
                Physics.IgnoreCollision(own, other, ignore);
        }
    }
}
