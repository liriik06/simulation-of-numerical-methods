using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Lightweight validation that does not depend on NUnit. Run it from
/// Tools > Numerical Methods > Validate Integrators.
/// </summary>
public static class IntegratorValidation
{
    private const float Tolerance = 0.00001f;

    [MenuItem("Tools/Numerical Methods/Validate Integrators")]
    public static void ValidateAll()
    {
        ValidateExplicitEuler();
        ValidateSymplecticEuler();
        ValidateVelocityVerlet();
        ValidateRungeKutta4();
        ValidateStepDiagnostics();
        Debug.Log("Numerical integrator validation passed.");
    }

    private static void ValidateExplicitEuler()
    {
        CustomBody2D body = CreateBody();
        var evaluator = new ConstantAccelerationEvaluator(new Vector2(0f, -2f));

        new ExplicitEuler().Step(new[] { body }, 0f, 1f, evaluator);

        RequireVector(new Vector2(1f, 0f), body.position, "Explicit Euler position");
        RequireVector(new Vector2(1f, -2f), body.velocity, "Explicit Euler velocity");
        Require(evaluator.CallCount == 1, "Explicit Euler must evaluate force once.");
    }

    private static void ValidateSymplecticEuler()
    {
        CustomBody2D body = CreateBody();
        var evaluator = new ConstantAccelerationEvaluator(new Vector2(0f, -2f));

        new SymplecticEuler().Step(new[] { body }, 0f, 1f, evaluator);

        RequireVector(new Vector2(1f, -2f), body.position, "Symplectic Euler position");
        RequireVector(new Vector2(1f, -2f), body.velocity, "Symplectic Euler velocity");
        Require(evaluator.CallCount == 1, "Symplectic Euler must evaluate force once.");
    }

    private static void ValidateVelocityVerlet()
    {
        CustomBody2D body = CreateBody();
        var evaluator = new ConstantAccelerationEvaluator(new Vector2(0f, -2f));

        new VerletIntegrator().Step(new[] { body }, 0f, 1f, evaluator);

        RequireVector(new Vector2(1f, -1f), body.position, "Velocity Verlet position");
        RequireVector(new Vector2(1f, -2f), body.velocity, "Velocity Verlet velocity");
        Require(evaluator.CallCount == 2, "Velocity Verlet must evaluate force twice.");
    }

    private static void ValidateRungeKutta4()
    {
        var body = new CustomBody2D(new Vector2(1f, 0f))
        {
            velocity = Vector2.zero,
            canRotate = false
        };
        var evaluator = new HarmonicOscillatorEvaluator();

        new RungeKutta4().Step(new[] { body }, 0f, 0.1f, evaluator);

        RequireClose(Mathf.Cos(0.1f), body.position.x, "RK4 oscillator position");
        RequireClose(-Mathf.Sin(0.1f), body.velocity.x, "RK4 oscillator velocity");
        Require(evaluator.CallCount == 4, "RK4 must evaluate force four times.");
    }

    private static void ValidateStepDiagnostics()
    {
        var diagnostics = new PhysicsStepDiagnostics(
            time: 0.02f,
            energyBeforeIntegration: 10f,
            energyAfterIntegration: 10.5f,
            energyAfterCollisions: 9.75f,
            energyAfterRopePositionConstraints: 9.6f,
            energyAfterRopeConstraints: 9.5f);

        RequireClose(
            0.5f,
            diagnostics.IntegratorEnergyDelta,
            "Integrator energy delta");

        RequireClose(
            -0.75f,
            diagnostics.CollisionEnergyDelta,
            "Collision energy delta");

        RequireClose(
            -0.15f,
            diagnostics.RopePositionEnergyDelta,
            "Rope position energy delta");

        RequireClose(
            -0.1f,
            diagnostics.RopeVelocityEnergyDelta,
            "Rope velocity energy delta");

        RequireClose(
            -0.25f,
            diagnostics.RopeConstraintEnergyDelta,
            "Rope energy delta");

        RequireClose(
            -1f,
            diagnostics.TotalConstraintEnergyDelta,
            "Total constraint energy delta");
    }

    private static CustomBody2D CreateBody()
    {
        return new CustomBody2D(Vector2.zero)
        {
            velocity = Vector2.right,
            canRotate = false
        };
    }

    private static void RequireVector(Vector2 expected, Vector2 actual, string label)
    {
        RequireClose(expected.x, actual.x, label + " X");
        RequireClose(expected.y, actual.y, label + " Y");
    }

    private static void RequireClose(float expected, float actual, string label)
    {
        Require(
            Mathf.Abs(expected - actual) <= Tolerance,
            $"{label}: expected {expected}, got {actual}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class ConstantAccelerationEvaluator : IForceEvaluator
    {
        private readonly Vector2 acceleration;

        public int CallCount { get; private set; }

        public ConstantAccelerationEvaluator(Vector2 acceleration)
        {
            this.acceleration = acceleration;
        }

        public void Evaluate(
            IReadOnlyList<CustomBody2D> bodies,
            IReadOnlyList<BodyState> states,
            float time,
            Vector2[] linearAccelerations,
            float[] angularAccelerations)
        {
            CallCount++;
            for (int i = 0; i < bodies.Count; i++)
            {
                linearAccelerations[i] = acceleration;
                angularAccelerations[i] = 0f;
            }
        }
    }

    private sealed class HarmonicOscillatorEvaluator : IForceEvaluator
    {
        public int CallCount { get; private set; }

        public void Evaluate(
            IReadOnlyList<CustomBody2D> bodies,
            IReadOnlyList<BodyState> states,
            float time,
            Vector2[] linearAccelerations,
            float[] angularAccelerations)
        {
            CallCount++;
            for (int i = 0; i < bodies.Count; i++)
            {
                linearAccelerations[i] = -states[i].position;
                angularAccelerations[i] = 0f;
            }
        }
    }
}
