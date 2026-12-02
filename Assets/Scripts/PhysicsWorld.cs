using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

public readonly struct PhysicsStepDiagnostics
{
    public readonly double time;
    public readonly float energyBeforeIntegration;
    public readonly float energyAfterIntegration;
    public readonly float energyAfterCollisions;
    public readonly float energyAfterRopePositionConstraints;
    public readonly float energyAfterRopeConstraints;

    public float IntegratorEnergyDelta => energyAfterIntegration - energyBeforeIntegration;
    public float CollisionEnergyDelta => energyAfterCollisions - energyAfterIntegration;
    public float RopePositionEnergyDelta =>
        energyAfterRopePositionConstraints - energyAfterCollisions;
    public float RopeVelocityEnergyDelta =>
        energyAfterRopeConstraints - energyAfterRopePositionConstraints;
    public float RopeConstraintEnergyDelta => energyAfterRopeConstraints - energyAfterCollisions;
    public float TotalConstraintEnergyDelta => energyAfterRopeConstraints - energyAfterIntegration;

    public PhysicsStepDiagnostics(
        double time,
        float energyBeforeIntegration,
        float energyAfterIntegration,
        float energyAfterCollisions,
        float energyAfterRopePositionConstraints,
        float energyAfterRopeConstraints)
    {
        this.time = time;
        this.energyBeforeIntegration = energyBeforeIntegration;
        this.energyAfterIntegration = energyAfterIntegration;
        this.energyAfterCollisions = energyAfterCollisions;
        this.energyAfterRopePositionConstraints = energyAfterRopePositionConstraints;
        this.energyAfterRopeConstraints = energyAfterRopeConstraints;
    }
}

public class PhysicsWorld : MonoBehaviour, IForceEvaluator
{
    public enum IntegrationMethod
    {
        ExplicitEuler,
        SymplecticEuler,
        VerletIntegrator,
        RungeKutta4
    }

    [Header("Settings")]
    public IntegrationMethod method = IntegrationMethod.SymplecticEuler;
    public Vector2 gravity = new Vector2(0, -9.81f);

    [Header("Constraint Solver")]
    public bool solveCollisions = true;
    public bool solveRopeConstraints = true;

    [Header("Trajectory Recording")]
    public bool recordTrajectory = true;
    [Min(1)] public int sampleEveryFixedStep = 1;
    public string outputDirectoryName = "NumericalMethodTrajectories";
    [Tooltip("Absolute CSV output folder selected in the start menu. Leave empty to use Application.persistentDataPath/outputDirectoryName.")]
    public string outputDirectoryPath = "";

    [Header("Experiment Timer")]
    [Tooltip("Stop Play Mode (or quit a build) after the configured amount of simulated time.")]
    public bool autoStopAfterDuration = true;
    [Min(0.001f)]
    [Tooltip("Experiment duration in simulated seconds. The final integration step is shortened when necessary.")]
    public float experimentDuration = 10f;

    private PhysicsObject[] allObjects;
    private CustomBody2D[] bodies;
    private BodyState[] integratedStates;
    private IIntegrator integrator;
    private IntegrationMethod activeMethod;
    private RopeJoint[] allRopes;
    private TrajectoryRecorder trajectoryRecorder;
    private float simulationTime;
    private int fixedStepIndex;
    private bool experimentCompleted;

    public string CurrentIntegratorName => integrator?.DisplayName ?? method.ToString();
    public float SimulationTime => simulationTime;
    public float RemainingExperimentTime => autoStopAfterDuration
        ? Mathf.Max(0f, experimentDuration - simulationTime)
        : float.PositiveInfinity;
    public PhysicsStepDiagnostics LastStepDiagnostics { get; private set; }
    public string LastSavedTrajectoryPath { get; private set; }

    void Awake()
    {
        SimulationSessionSettings.TryApplyTo(this);
    }

    void Start()
    {
        allObjects = FindObjectsByType<PhysicsObject>();
        allRopes = FindObjectsByType<RopeJoint>(); // Собираем все верёвки на сцене

        bodies = new CustomBody2D[allObjects.Length];
        integratedStates = new BodyState[allObjects.Length];
        for (int i = 0; i < allObjects.Length; i++)
        {
            bodies[i] = allObjects[i].body;
        }

        SelectIntegrator();
        trajectoryRecorder = new TrajectoryRecorder(ResolveOutputDirectory());
        BeginTrajectoryRecording();
        RecordInitialState();

        if (recordTrajectory && !HasTrackedObjects())
        {
            Debug.LogWarning(
                "Trajectory recording is enabled, but no PhysicsObject has trackTrajectory selected.");
        }
    }

    void FixedUpdate()
    {
        if (experimentCompleted || bodies == null || bodies.Length == 0) return;

        if (autoStopAfterDuration && simulationTime >= experimentDuration)
        {
            CompleteExperiment();
            return;
        }

        float remainingTime = autoStopAfterDuration
            ? Mathf.Max(0f, experimentDuration - simulationTime)
            : float.PositiveInfinity;
        float dt = autoStopAfterDuration
            ? Mathf.Min(Time.fixedDeltaTime, remainingTime)
            : Time.fixedDeltaTime;
        bool isFinalStep = autoStopAfterDuration && remainingTime <= Time.fixedDeltaTime;

        if (integrator == null || activeMethod != method)
        {
            FlushTrajectory();
            SelectIntegrator();
            BeginTrajectoryRecording();
        }

        float energyBeforeIntegration = CalculateMechanicalEnergy();
        integrator.Step(bodies, simulationTime, dt, this);
        float energyAfterIntegration = CalculateMechanicalEnergy();
        CaptureIntegratedStates();

        // Constraint phases are intentionally separate from integration so
        // their numerical influence can be measured independently.
        if (solveCollisions)
        {
            ResolveSATCollisions();
        }
        float energyAfterCollisions = CalculateMechanicalEnergy();

        // Rope constraints are split into two phases so their energy effects
        // can be measured independently.
        if (solveRopeConstraints)
        {
            ResolveRopePositionConstraints();
        }
        float energyAfterRopePositionConstraints = CalculateMechanicalEnergy();

        if (solveRopeConstraints)
        {
            ResolveRopeVelocityConstraints();
        }
        float energyAfterRopeConstraints = CalculateMechanicalEnergy();

        float sampleTime = isFinalStep
            ? experimentDuration
            : simulationTime + dt;
        LastStepDiagnostics = new PhysicsStepDiagnostics(
            sampleTime,
            energyBeforeIntegration,
            energyAfterIntegration,
            energyAfterCollisions,
            energyAfterRopePositionConstraints,
            energyAfterRopeConstraints);

        bool isScheduledSample = fixedStepIndex % Mathf.Max(1, sampleEveryFixedStep) == 0;
        if (recordTrajectory && (isScheduledSample || isFinalStep))
        {
            RecordTrackedObjects(sampleTime, LastStepDiagnostics);
        }

        foreach (var obj in allObjects)
        {
            obj.body.ClearForces();
        }

        simulationTime = sampleTime;
        fixedStepIndex++;

        if (isFinalStep)
        {
            CompleteExperiment();
        }
    }

    void OnDisable()
    {
        FlushTrajectory();
    }

    void OnApplicationQuit()
    {
        FlushTrajectory();
    }

    /// <summary>
    /// Evaluates accelerations for the supplied integration stage. Position-
    /// or velocity-dependent forces should read values from states, not from
    /// the bodies, so RK4 receives a fresh force calculation at every stage.
    /// </summary>
    public void Evaluate(
        IReadOnlyList<CustomBody2D> stageBodies,
        IReadOnlyList<BodyState> states,
        float time,
        Vector2[] linearAccelerations,
        float[] angularAccelerations)
    {
        for (int i = 0; i < stageBodies.Count; i++)
        {
            CustomBody2D body = stageBodies[i];

            if (body.isStatic)
            {
                linearAccelerations[i] = Vector2.zero;
                angularAccelerations[i] = 0f;
                continue;
            }

            // Gravity is an acceleration. Other accumulated forces are
            // converted through inverse mass for every intermediate stage.
            linearAccelerations[i] = gravity + body.force * body.InverseMass;
            angularAccelerations[i] = body.canRotate
                ? body.torque * body.InverseInertia
                : 0f;
        }
    }

    public float CalculateKineticEnergy()
    {
        if (bodies == null) return 0f;

        float energy = 0f;
        foreach (CustomBody2D body in bodies)
        {
            energy += body.KineticEnergy;
        }

        return energy;
    }

    public float CalculateGravitationalPotentialEnergy()
    {
        if (bodies == null) return 0f;

        float energy = 0f;
        foreach (CustomBody2D body in bodies)
        {
            if (body.isStatic) continue;
            energy -= body.mass * Vector2.Dot(gravity, body.position);
        }

        return energy;
    }

    public float CalculateMechanicalEnergy()
    {
        return CalculateKineticEnergy() + CalculateGravitationalPotentialEnergy();
    }

    public string SaveTrajectoryNow()
    {
        string savedPath = FlushTrajectory();
        BeginTrajectoryRecording();
        return savedPath;
    }

    private void RecordInitialState()
    {
        CaptureIntegratedStates();
        float initialEnergy = CalculateMechanicalEnergy();
        LastStepDiagnostics = new PhysicsStepDiagnostics(
            time: 0f,
            energyBeforeIntegration: initialEnergy,
            energyAfterIntegration: initialEnergy,
            energyAfterCollisions: initialEnergy,
            energyAfterRopePositionConstraints: initialEnergy,
            energyAfterRopeConstraints: initialEnergy);

        if (recordTrajectory)
        {
            RecordTrackedObjects(0f, LastStepDiagnostics);
        }
    }

    private void CompleteExperiment()
    {
        if (experimentCompleted) return;

        experimentCompleted = true;

        string savedPath = FlushTrajectory();

        Debug.Log(
            $"Experiment completed at simulated time {simulationTime:0.#########} s." +
            (string.IsNullOrEmpty(savedPath) ? "" : $" CSV: {savedPath}"));

        // Переходим на сцену меню
        SceneManager.LoadScene("SampleScene");
    }

    private void CaptureIntegratedStates()
    {
        for (int i = 0; i < bodies.Length; i++)
        {
            integratedStates[i] = BodyState.FromBody(bodies[i]);
        }
    }

    private bool HasTrackedObjects()
    {
        foreach (PhysicsObject physicsObject in allObjects)
        {
            if (physicsObject != null && physicsObject.trackTrajectory) return true;
        }

        return false;
    }

    private void RecordTrackedObjects(float time, PhysicsStepDiagnostics diagnostics)
    {
        for (int i = 0; i < allObjects.Length; i++)
        {
            PhysicsObject physicsObject = allObjects[i];
            if (physicsObject == null || !physicsObject.trackTrajectory) continue;

            trajectoryRecorder.Record(
                time,
                physicsObject.TrajectoryName,
                physicsObject.body,
                integratedStates[i],
                gravity,
                diagnostics);
        }
    }

    private void BeginTrajectoryRecording()
    {
        if (trajectoryRecorder == null) return;

        trajectoryRecorder.Begin(
            activeMethod.ToString(),
            CurrentIntegratorName,
            Time.fixedDeltaTime,
            autoStopAfterDuration,
            experimentDuration,
            solveCollisions,
            solveRopeConstraints);
    }

    private string ResolveOutputDirectory()
    {
        if (!string.IsNullOrWhiteSpace(outputDirectoryPath))
        {
            return Path.GetFullPath(outputDirectoryPath.Trim());
        }

        string safeDirectoryName = string.IsNullOrWhiteSpace(outputDirectoryName)
            ? "NumericalMethodTrajectories"
            : outputDirectoryName.Trim();
        return Path.Combine(Application.persistentDataPath, safeDirectoryName);
    }

    private string FlushTrajectory()
    {
        if (trajectoryRecorder == null) return null;

        string savedPath = trajectoryRecorder.Flush();
        if (!string.IsNullOrEmpty(savedPath))
        {
            LastSavedTrajectoryPath = savedPath;
            Debug.Log($"Trajectory saved: {savedPath}");
        }

        return savedPath;
    }

    private void SelectIntegrator()
    {
        activeMethod = method;
        integrator = method switch
        {
            IntegrationMethod.ExplicitEuler => new ExplicitEuler(),
            IntegrationMethod.SymplecticEuler => new SymplecticEuler(),
            IntegrationMethod.VerletIntegrator => new VerletIntegrator(),
            IntegrationMethod.RungeKutta4 => new RungeKutta4(),
            _ => new SymplecticEuler()
        };
    }

    private sealed class TrajectoryRecorder
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly string outputDirectory;
        private readonly StringBuilder csv = new StringBuilder(16 * 1024);
        private readonly CultureInfo excelCulture;
        private readonly char separator;
        private string methodFileName = "Unknown";
        private string methodName = "Unknown";
        private string methodDisplayName = "Unknown";
        private float fixedDeltaTime;
        private bool autoStopEnabled;
        private float configuredDuration;
        private bool collisionsEnabled;
        private bool ropeConstraintsEnabled;
        private int sampleCount;

        public TrajectoryRecorder(string outputDirectory)
        {
            this.outputDirectory = outputDirectory;

            excelCulture = CultureInfo.CurrentCulture;
            string listSeparator = excelCulture.TextInfo.ListSeparator;
            separator = string.IsNullOrEmpty(listSeparator) ? ';' : listSeparator[0];
        }

        public void Begin(
            string methodEnumName,
            string methodDisplayName,
            float fixedDeltaTime,
            bool autoStopEnabled,
            float configuredDuration,
            bool collisionsEnabled,
            bool ropeConstraintsEnabled)
        {
            csv.Clear();
            sampleCount = 0;
            methodFileName = SanitizeFileName(methodEnumName);
            methodName = methodEnumName;
            this.methodDisplayName = methodDisplayName;
            this.fixedDeltaTime = fixedDeltaTime;
            this.autoStopEnabled = autoStopEnabled;
            this.configuredDuration = configuredDuration;
            this.collisionsEnabled = collisionsEnabled;
            this.ropeConstraintsEnabled = ropeConstraintsEnabled;

            // Excel uses this directive to select the delimiter without opening
            // the text-import wizard. Numbers use the current OS/Excel culture.
            csv.Append("sep=").Append(separator).AppendLine();
            AppendColumns(
                "time_s", "x", "y", "object", "method", "method_display_name",
                "fixed_delta_time_s", "auto_stop_enabled", "experiment_duration_s",
                "collisions_enabled", "rope_constraints_enabled",
                "integrated_x", "integrated_y", "correction_x", "correction_y",
                "correction_distance", "velocity_x", "velocity_y",
                "body_kinetic_energy", "body_potential_energy", "body_mechanical_energy",
                "world_energy_before_integration", "world_energy_after_integration",
                "world_energy_after_collisions", "world_energy_after_rope_position_constraints",
                "world_energy_after_rope_constraints",
                "integrator_energy_delta", "collision_energy_delta",
                "rope_position_energy_delta", "rope_velocity_energy_delta",
                "rope_constraint_energy_delta", "total_constraint_energy_delta");
        }

        public void Record(
            float time,
            string objectName,
            CustomBody2D body,
            BodyState integratedState,
            Vector2 gravity,
            PhysicsStepDiagnostics diagnostics)
        {
            Vector2 correction = body.position - integratedState.position;
            float potentialEnergy = body.isStatic
                ? 0f
                : -body.mass * Vector2.Dot(gravity, body.position);
            float kineticEnergy = body.KineticEnergy;

            AppendFloat(csv, time);
            AppendSeparator();
            AppendFloat(csv, body.position.x);
            AppendSeparator();
            AppendFloat(csv, body.position.y);
            AppendSeparator();
            csv.Append(EscapeCsv(objectName));
            AppendSeparator();
            csv.Append(EscapeCsv(methodName));
            AppendSeparator();
            csv.Append(EscapeCsv(methodDisplayName));
            AppendSeparator();
            AppendFloat(csv, fixedDeltaTime);
            AppendSeparator();
            csv.Append(autoStopEnabled ? "true" : "false");
            AppendSeparator();
            AppendFloat(csv, configuredDuration);
            AppendSeparator();
            csv.Append(collisionsEnabled ? "true" : "false");
            AppendSeparator();
            csv.Append(ropeConstraintsEnabled ? "true" : "false");
            AppendSeparator();
            AppendFloat(csv, integratedState.position.x);
            AppendSeparator();
            AppendFloat(csv, integratedState.position.y);
            AppendSeparator();
            AppendFloat(csv, correction.x);
            AppendSeparator();
            AppendFloat(csv, correction.y);
            AppendSeparator();
            AppendFloat(csv, correction.magnitude);
            AppendSeparator();
            AppendFloat(csv, body.velocity.x);
            AppendSeparator();
            AppendFloat(csv, body.velocity.y);
            AppendSeparator();
            AppendFloat(csv, kineticEnergy);
            AppendSeparator();
            AppendFloat(csv, potentialEnergy);
            AppendSeparator();
            AppendFloat(csv, kineticEnergy + potentialEnergy);
            AppendSeparator();
            AppendFloat(csv, diagnostics.energyBeforeIntegration);
            AppendSeparator();
            AppendFloat(csv, diagnostics.energyAfterIntegration);
            AppendSeparator();
            AppendFloat(csv, diagnostics.energyAfterCollisions);
            AppendSeparator();
            AppendFloat(csv, diagnostics.energyAfterRopePositionConstraints);
            AppendSeparator();
            AppendFloat(csv, diagnostics.energyAfterRopeConstraints);
            AppendSeparator();
            AppendFloat(csv, diagnostics.IntegratorEnergyDelta);
            AppendSeparator();
            AppendFloat(csv, diagnostics.CollisionEnergyDelta);
            AppendSeparator();
            AppendFloat(csv, diagnostics.RopePositionEnergyDelta);
            AppendSeparator();
            AppendFloat(csv, diagnostics.RopeVelocityEnergyDelta);
            AppendSeparator();
            AppendFloat(csv, diagnostics.RopeConstraintEnergyDelta);
            AppendSeparator();
            AppendFloat(csv, diagnostics.TotalConstraintEnergyDelta);
            csv.AppendLine();

            sampleCount++;
        }

        public string Flush()
        {
            if (sampleCount == 0) return null;

            Directory.CreateDirectory(outputDirectory);
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", Invariant);
            string fileName = $"trajectory_{methodFileName}_{timestamp}.csv";
            string path = Path.Combine(outputDirectory, fileName);
            File.WriteAllText(path, csv.ToString(), new UTF8Encoding(true));

            csv.Clear();
            sampleCount = 0;
            return path;
        }

        private void AppendColumns(params string[] values)
        {
            for (int index = 0; index < values.Length; index++)
            {
                if (index > 0) AppendSeparator();
                csv.Append(EscapeCsv(values[index]));
            }

            csv.AppendLine();
        }

        private void AppendSeparator()
        {
            csv.Append(separator);
        }

        private void AppendFloat(StringBuilder builder, float value)
        {
            builder.Append(value.ToString("0.#########", excelCulture));
        }

        private string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (!value.Contains(separator.ToString()) && !value.Contains("\"") &&
                !value.Contains("\n") && !value.Contains("\r"))
            {
                return value;
            }

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string SanitizeFileName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "Unknown";

            char[] invalidCharacters = Path.GetInvalidFileNameChars();
            var result = new StringBuilder(value.Length);
            foreach (char character in value)
            {
                result.Append(Array.IndexOf(invalidCharacters, character) >= 0 ? '_' : character);
            }

            return result.ToString();
        }
    }

    // First rope phase: correct positions only.
    // Its energy delta is measured separately from velocity correction.
    private void ResolveRopePositionConstraints()
    {
        if (allRopes == null) return;

        foreach (RopeJoint rope in allRopes)
        {
            if (!TryGetRopeGeometry(
                    rope,
                    out CustomBody2D bodyA,
                    out CustomBody2D bodyB,
                    out Vector2 delta,
                    out float currentDistance))
            {
                continue;
            }

            float error = currentDistance - rope.length;
            bool violatesConstraint = rope.isRigidRod
                ? Mathf.Abs(error) > 0.001f
                : error > 0f;

            if (!violatesConstraint) continue;

            float invMassA = bodyA.InverseMass;
            float invMassB = bodyB != null ? bodyB.InverseMass : 0f;
            float totalInverseMass = invMassA + invMassB;

            if (totalInverseMass <= 0f) continue;

            Vector2 normal = delta / currentDistance;
            Vector2 correction = normal * (error / totalInverseMass);

            if (!bodyA.isStatic)
            {
                bodyA.position -= correction * invMassA;
            }

            if (bodyB != null && !bodyB.isStatic)
            {
                bodyB.position += correction * invMassB;
            }
        }
    }

    // Second rope phase: correct velocities only, using the positions after
    // all rope position corrections have been applied.
    private void ResolveRopeVelocityConstraints()
    {
        if (allRopes == null) return;

        foreach (RopeJoint rope in allRopes)
        {
            if (!TryGetRopeGeometry(
                    rope,
                    out CustomBody2D bodyA,
                    out CustomBody2D bodyB,
                    out Vector2 delta,
                    out float currentDistance))
            {
                continue;
            }

            // A rigid rod constrains radial velocity in both directions.
            // A rope constrains outward radial velocity only while taut.
            bool constraintIsActive = rope.isRigidRod ||
                                      currentDistance >= rope.length - 0.001f;
            if (!constraintIsActive) continue;

            float invMassA = bodyA.InverseMass;
            float invMassB = bodyB != null ? bodyB.InverseMass : 0f;
            float totalInverseMass = invMassA + invMassB;

            if (totalInverseMass <= 0f) continue;

            Vector2 normal = delta / currentDistance;
            Vector2 velA = bodyA.velocity;
            Vector2 velB = bodyB != null ? bodyB.velocity : Vector2.zero;
            Vector2 relativeVelocity = velA - velB;

            float velocityAlongNormal = Vector2.Dot(relativeVelocity, normal);

            // For a rope, only positive radial velocity stretches the rope.
            // A rigid rod must suppress both inward and outward radial motion.
            bool shouldCorrectVelocity = rope.isRigidRod
                ? Mathf.Abs(velocityAlongNormal) > 0.00001f
                : velocityAlongNormal > 0.00001f;

            if (!shouldCorrectVelocity) continue;

            Vector2 impulse = normal * (velocityAlongNormal / totalInverseMass);

            if (!bodyA.isStatic)
            {
                bodyA.velocity -= impulse * invMassA;
            }

            if (bodyB != null && !bodyB.isStatic)
            {
                bodyB.velocity += impulse * invMassB;
            }
        }
    }

    // Returns the two bodies and the current geometry of a rope constraint.
    // If connectedBody is null, bodyB is null and worldAnchorB is used.
    private bool TryGetRopeGeometry(
        RopeJoint rope,
        out CustomBody2D bodyA,
        out CustomBody2D bodyB,
        out Vector2 delta,
        out float currentDistance)
    {
        bodyA = null;
        bodyB = null;
        delta = Vector2.zero;
        currentDistance = 0f;

        if (rope == null || rope.ownerObject == null || rope.ownerObject.body == null)
        {
            return false;
        }

        bodyA = rope.ownerObject.body;
        bodyB = rope.connectedBody != null ? rope.connectedBody.body : null;

        Vector2 posA = bodyA.position;
        Vector2 posB = bodyB != null ? bodyB.position : rope.worldAnchorB;

        delta = posA - posB;
        currentDistance = delta.magnitude;

        return currentDistance >= 0.0001f;
    }

    private void ResolveSATCollisions()
    {
        for (int i = 0; i < allObjects.Length; i++)
        {
            for (int j = i + 1; j < allObjects.Length; j++)
            {
                CustomBody2D a = allObjects[i].body;
                CustomBody2D b = allObjects[j].body;

                if (a.isStatic && b.isStatic) continue;

                // НОВОЕ: Проверка битовой маски слоев
                // Сдвигаем 1 на номер слоя объекта и проверяем, есть ли этот бит в маске другого
                bool aCanCollideWithB = (a.collisionMask & (1 << b.layer)) != 0;
                bool bCanCollideWithA = (b.collisionMask & (1 << a.layer)) != 0;

                // Если хотя бы один объект не хочет сталкиваться с другим — пропускаем
                if (!aCanCollideWithB || !bCanCollideWithA) continue;

                Vector2 normal;
                float penetration;

                // ... остальной код TestSAT и разрешения коллизий остается без изменений ...

                // Если SAT нашел столкновение, раздвигаем объекты
                // ЕСЛИ SAT НАШЕЛ СТОЛКНОВЕНИЕ:
                if (TestSAT(a, b, out normal, out penetration))
                {
                    float totalInverseMass = a.InverseMass + b.InverseMass;
                    if (totalInverseMass <= 0) continue;

                    // 1. Расталкивание (Position Correction)
                    Vector2 correction = normal * (penetration / totalInverseMass);
                    if (!a.isStatic) a.position += correction * a.InverseMass;
                    if (!b.isStatic) b.position -= correction * b.InverseMass;

                    // 2. Находим точку контакта для расчета крутящего момента
                    Vector2 contactPoint = FindContactPoint(a, b, normal);

                    // Векторы от центров масс до точки контакта
                    Vector2 rA = contactPoint - a.position;
                    Vector2 rB = contactPoint - b.position;

                    // 3. Вычисляем полные скорости точек контакта (линейная + угловая)
                    // Векторное произведение в 2D (w x r) = (-w * r.y, w * r.x)
                    Vector2 vA = a.velocity + new Vector2(-a.angularVelocity * rA.y, a.angularVelocity * rA.x);
                    Vector2 vB = b.velocity + new Vector2(-b.angularVelocity * rB.y, b.angularVelocity * rB.x);
                    Vector2 relativeVelocity = vA - vB;

                    float velocityAlongNormal = Vector2.Dot(relativeVelocity, normal);
                    if (velocityAlongNormal > 0) continue; // Объекты уже разлетаются

                    // 4. Рассчитываем эффективную массу с учетом инерции
                    float rA_cross_N = rA.x * normal.y - rA.y * normal.x; // Векторное произведение в 2D (скаляр)
                    float rB_cross_N = rB.x * normal.y - rB.y * normal.x;

                    float angularEffect = (rA_cross_N * rA_cross_N) * a.InverseInertia +
                                          (rB_cross_N * rB_cross_N) * b.InverseInertia;

                    float effectiveMass = a.InverseMass + b.InverseMass + angularEffect;

                    // 5. Вычисляем и применяем импульс (Импульс = Сила * Время)
                    float restitution = 0.3f; // Небольшая упругость
                    float j1 = -(1f + restitution) * velocityAlongNormal / effectiveMass;
                    Vector2 impulse = normal * j1;

                    // Линейный импульс
                    if (!a.isStatic) a.velocity += impulse * a.InverseMass;
                    if (!b.isStatic) b.velocity -= impulse * b.InverseMass;

                    // Угловой импульс (Крутящий момент)
                    if (!a.isStatic && a.canRotate) a.angularVelocity += rA_cross_N * j1 * a.InverseInertia;
                    if (!b.isStatic && b.canRotate) b.angularVelocity -= rB_cross_N * j1 * b.InverseInertia;
                }
            }
        }
    } // Конец метода ResolveSATCollisions

    private Vector2 FindContactPoint(CustomBody2D a, CustomBody2D b, Vector2 normal)
    {
        // Нормаль всегда указывает от B к A.
        if (a.bodyForm == form.circle)
            return a.position - normal * a.radius;

        if (b.bodyForm == form.circle)
            return b.position + normal * b.radius;

        // Для полигонов: ищем вершину объекта B, которая глубже всего проникла в A
        Vector2[] vertsB = b.GetVertices();
        float maxProj = -float.MaxValue;
        Vector2 contact = b.position;

        foreach (var v in vertsB)
        {
            float proj = Vector2.Dot(v, normal);
            if (proj > maxProj)
            {
                maxProj = proj;
                contact = v;
            }
        }
        return contact;
    }

    // ---------------------- ЛОГИКА SAT (ТЕОРЕМА РАЗДЕЛЯЮЩЕЙ ОСИ) ----------------------

    private bool TestSAT(CustomBody2D a, CustomBody2D b, out Vector2 normal, out float penetration)
    {
        normal = Vector2.zero;
        penetration = float.MaxValue;

        // Вариант 1: Круг против Круга (быстрая проверка без SAT)
        if (a.bodyForm == form.circle && b.bodyForm == form.circle)
        {
            Vector2 dir = a.position - b.position;
            float dist = dir.magnitude;
            float sumRadii = a.radius + b.radius;
            if (dist >= sumRadii) return false;

            normal = dir.normalized;
            penetration = sumRadii - dist;
            return true;
        }

        Vector2[] vertsA = a.GetVertices();
        Vector2[] vertsB = b.GetVertices();

        // Вариант 2: Многоугольник против Многоугольника (Квадраты, Треугольники)
        if (vertsA != null && vertsB != null)
        {
            // Проверяем оси объекта A
            if (!CheckPolygonAxes(vertsA, vertsB, ref normal, ref penetration)) return false;
            // Проверяем оси объекта B
            if (!CheckPolygonAxes(vertsB, vertsA, ref normal, ref penetration)) return false;
        }
        // Вариант 3: Многоугольник против Круга
        else
        {
            CustomBody2D circle = (a.bodyForm == form.circle) ? a : b;
            Vector2[] poly = (a.bodyForm == form.circle) ? vertsB : vertsA;

            if (!CheckCirclePolygonAxes(circle, poly, ref normal, ref penetration)) return false;
        }

        // Финальная корректировка нормали: 
        // она всегда должна выталкивать объект A от объекта B
        Vector2 direction = a.position - b.position;
        if (Vector2.Dot(direction, normal) < 0)
        {
            normal = -normal;
        }

        return true;
    }

    private bool CheckPolygonAxes(Vector2[] polyA, Vector2[] polyB, ref Vector2 smallestNormal, ref float minPenetration)
    {
        for (int i = 0; i < polyA.Length; i++)
        {
            // Получаем ребро многоугольника
            Vector2 p1 = polyA[i];
            Vector2 p2 = polyA[(i + 1) % polyA.Length];
            Vector2 edge = p2 - p1;

            // Нормаль к ребру (ось для проецирования)
            Vector2 axis = new Vector2(-edge.y, edge.x).normalized;

            ProjectPolygon(axis, polyA, out float minA, out float maxA);
            ProjectPolygon(axis, polyB, out float minB, out float maxB);

            // Если проекции не пересекаются — между объектами есть пустое пространство!
            if (minA >= maxB || minB >= maxA) return false;

            // Считаем глубину пересечения
            float axisDepth = Mathf.Min(maxB - minA, maxA - minB);
            if (axisDepth < minPenetration)
            {
                minPenetration = axisDepth;
                smallestNormal = axis;
            }
        }
        return true;
    }

    private bool CheckCirclePolygonAxes(CustomBody2D circle, Vector2[] poly, ref Vector2 smallestNormal, ref float minPenetration)
    {
        // 1. Проверяем все оси многоугольника
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 edge = poly[(i + 1) % poly.Length] - poly[i];
            Vector2 axis = new Vector2(-edge.y, edge.x).normalized;

            ProjectPolygon(axis, poly, out float minA, out float maxA);
            ProjectCircle(axis, circle, out float minB, out float maxB);

            if (minA >= maxB || minB >= maxA) return false;

            float axisDepth = Mathf.Min(maxB - minA, maxA - minB);
            if (axisDepth < minPenetration)
            {
                minPenetration = axisDepth;
                smallestNormal = axis;
            }
        }

        // 2. Для круга нужна еще одна ось: от ближайшей вершины полигона к центру круга
        int closestVertIndex = 0;
        float minSqDist = float.MaxValue;
        for (int i = 0; i < poly.Length; i++)
        {
            float sqDist = (poly[i] - circle.position).sqrMagnitude;
            if (sqDist < minSqDist)
            {
                minSqDist = sqDist;
                closestVertIndex = i;
            }
        }

        Vector2 closestAxis = (circle.position - poly[closestVertIndex]).normalized;
        ProjectPolygon(closestAxis, poly, out float pMinA, out float pMaxA);
        ProjectCircle(closestAxis, circle, out float pMinB, out float pMaxB);

        if (pMinA >= pMaxB || pMinB >= pMaxA) return false;

        float cAxisDepth = Mathf.Min(pMaxB - pMinA, pMaxA - pMinB);
        if (cAxisDepth < minPenetration)
        {
            minPenetration = cAxisDepth;
            smallestNormal = closestAxis;
        }

        return true;
    }

    private void ProjectPolygon(Vector2 axis, Vector2[] vertices, out float min, out float max)
    {
        min = Vector2.Dot(axis, vertices[0]);
        max = min;
        for (int i = 1; i < vertices.Length; i++)
        {
            float proj = Vector2.Dot(axis, vertices[i]);
            if (proj < min) min = proj;
            if (proj > max) max = proj;
        }
    }

    private void ProjectCircle(Vector2 axis, CustomBody2D circle, out float min, out float max)
    {
        float centerProj = Vector2.Dot(axis, circle.position);
        min = centerProj - circle.radius;
        max = centerProj + circle.radius;
    }
}
