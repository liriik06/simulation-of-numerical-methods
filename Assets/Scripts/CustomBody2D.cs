using UnityEngine;

[System.Serializable]
public class CustomBody2D
{
    public Vector2 position;
    public Vector2 velocity;
    public Vector2 force;

    public float mass = 1.0f;
    public bool isStatic = false;

    public form bodyForm = form.circle;
    public float radius = 0.5f;
    public float width = 1f;
    public float height = 1f;
    public float rotate = 0f; // Угол в градусах

    public int layer = 0;
    public int collisionMask = -1;

    // НОВОЕ: Угловая механика
    public bool canRotate = true;
    public float angularVelocity = 0f; // В радианах в секунду
    public float torque = 0f;          // Крутящий момент
    public float inertia = 1f;         // Момент инерции

    public float InverseMass => (isStatic || mass <= 0f) ? 0f : 1f / mass;
    // Если объект статичен или мы запретили ему вращаться — обратная инерция равна нулю
    public float InverseInertia => (isStatic || !canRotate || inertia <= 0f) ? 0f : 1f / inertia;
    public float TranslationalKineticEnergy => 0.5f * mass * velocity.sqrMagnitude;
    public float RotationalKineticEnergy => canRotate
        ? 0.5f * inertia * angularVelocity * angularVelocity
        : 0f;
    public float KineticEnergy => isStatic
        ? 0f
        : TranslationalKineticEnergy + RotationalKineticEnergy;

    public CustomBody2D(Vector2 startPosition, bool isStatic = false)
    {
        position = startPosition;
        this.isStatic = isStatic;
        velocity = Vector2.zero;
        force = Vector2.zero;
        angularVelocity = 0f;
        torque = 0f;
    }

    public void AddForce(Vector2 newForce)
    {
        if (!isStatic) force += newForce;
    }

    // Метод для добавления крутящего момента
    public void AddTorque(float newTorque)
    {
        if (!isStatic && canRotate) torque += newTorque;
    }

    public void ClearForces()
    {
        force = Vector2.zero;
        torque = 0f; // Очищаем и крутящий момент тоже
    }

    public Vector2[] GetVertices()
    {
        // ... (этот метод оставляем без изменений, как в прошлом ответе)
        if (bodyForm == form.circle) return null;

        float rad = rotate * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        float hw = width / 2f;
        float hh = height / 2f;

        Vector2[] corners;

        if (bodyForm == form.box)
        {
            corners = new Vector2[] {
                new Vector2(-hw, -hh), new Vector2(hw, -hh),
                new Vector2(hw, hh), new Vector2(-hw, hh)
            };
        }
        else
        {
            corners = new Vector2[] {
                new Vector2(0, hh), new Vector2(-hw, -hh), new Vector2(hw, -hh)
            };
        }

        Vector2[] verts = new Vector2[corners.Length];
        for (int i = 0; i < corners.Length; i++)
        {
            float x = corners[i].x * cos - corners[i].y * sin;
            float y = corners[i].x * sin + corners[i].y * cos;
            verts[i] = new Vector2(x, y) + position;
        }

        return verts;
    }
}
