using UnityEngine;

[RequireComponent(typeof(PhysicsObject))]
public class RopeJoint : MonoBehaviour
{
    [Header("Joint Settings")]
    public PhysicsObject connectedBody; // Второй объект (если пустой, цепляем за мировые координаты)
    public Vector2 worldAnchorB;       // Если connectedBody нет, это фиксированная точка в мире

    [Tooltip("Длина верёвки. Если 0, автоматически посчитается при старте по текущему расстоянию")]
    public float length = 0f;

    [Tooltip("Если включено — работает как жесткий стержень (не дает сжиматься и растягиваться). Если выключено — работает как верёвка (не дает только растягиваться)")]
    public bool isRigidRod = false;

    public PhysicsObject ownerObject { get; private set; }

    void Awake()
    {
        ownerObject = GetComponent<PhysicsObject>();
    }

    void Start()
    {
        // Если длина не задана вручную, вычисляем начальное расстояние
        if (length <= 0f)
        {
            Vector2 posA = ownerObject.body.position;
            Vector2 posB = connectedBody != null ? (Vector2)connectedBody.transform.position : worldAnchorB;
            length = Vector2.Distance(posA, posB);
        }
    }

    // Отрисовка линии верёвки в редакторе Unity для удобства
    void OnDrawGizmos()
    {
        if (ownerObject == null && GetComponent<PhysicsObject>() == null) return;
        Vector2 posA = transform.position;
        Vector2 posB = connectedBody != null ? connectedBody.transform.position : worldAnchorB;

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(posA, posB);
    }
}