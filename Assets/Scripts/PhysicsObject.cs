using UnityEngine;

public enum form
{
    circle,
    box,
    triangle
}

public class PhysicsObject : MonoBehaviour
{
    [Header("Physics Settings")]
    public bool isStatic = false;
    public bool canRotate = true; // НОВОЕ: Опциональное вращение
    public form form = form.circle;
    public float mass = 1f;

    [Header("Geometry")]
    public float radius = 0.5f;
    public float width = 1f;
    public float height = 1f;
    public float rotate = 0f;

    [Header("Collision Filtering")]
    public LayerMask collisionMask = -1;

    [Header("Experiment Tracking")]
    [Tooltip("Write this body's trajectory and energy to the experiment CSV file.")]
    public bool trackTrajectory = false;
    [Tooltip("Optional name used in CSV. The GameObject name is used when empty.")]
    public string trajectoryLabel = "";

    public CustomBody2D body { get; private set; }
    public string TrajectoryName => string.IsNullOrWhiteSpace(trajectoryLabel)
        ? gameObject.name
        : trajectoryLabel;

    void Awake()
    {
        body = new CustomBody2D(transform.position, isStatic);
        body.mass = mass;
        body.bodyForm = form;
        body.canRotate = canRotate; // Передаем настройку в ядро

        body.layer = gameObject.layer;
        body.collisionMask = collisionMask.value;

        // Рассчитываем геометрию и правильный момент инерции
        switch (form)
        {
            case form.circle:
                body.radius = radius;
                body.inertia = 0.5f * mass * (radius * radius);
                break;
            case form.box:
            case form.triangle: // Для треугольника возьмем приближенную инерцию прямоугольника
                body.width = width;
                body.height = height;
                body.rotate = rotate;
                body.inertia = (1f / 12f) * mass * (width * width + height * height);
                break;
        }
        ;
    }

    void Update()
    {
        transform.position = body.position;
        // Переменная rotate синхронизируется с графикой каждый кадр
        transform.rotation = Quaternion.Euler(0, 0, body.rotate);
    }
}
