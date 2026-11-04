using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Complete state of one body at a particular integration stage.
/// Rotation is stored in degrees to match Unity transforms, while angular
/// velocity is stored in radians per second.
/// </summary>
public struct BodyState
{
    public Vector2 position;
    public Vector2 velocity;
    public float rotationDegrees;
    public float angularVelocity;

    public static BodyState FromBody(CustomBody2D body)
    {
        return new BodyState
        {
            position = body.position,
            velocity = body.velocity,
            rotationDegrees = body.rotate,
            angularVelocity = body.angularVelocity
        };
    }

    public void ApplyTo(CustomBody2D body)
    {
        if (body.isStatic) return;

        body.position = position;
        body.velocity = velocity;

        if (body.canRotate)
        {
            body.rotate = rotationDegrees;
            body.angularVelocity = angularVelocity;
        }
    }
}

/// <summary>
/// Time derivative of <see cref="BodyState"/>.
/// </summary>
public struct BodyDerivative
{
    public Vector2 position;
    public Vector2 velocity;
    public float rotationDegrees;
    public float angularVelocity;
}

/// <summary>
/// Calculates accelerations for an arbitrary intermediate state of the world.
/// RK4 calls this four times per step, so forces that depend on position or
/// velocity must use the supplied states instead of the current body fields.
/// </summary>
public interface IForceEvaluator
{
    void Evaluate(
        IReadOnlyList<CustomBody2D> bodies,
        IReadOnlyList<BodyState> states,
        float time,
        Vector2[] linearAccelerations,
        float[] angularAccelerations);
}

/// <summary>
/// Advances the complete physics world by one fixed time step.
/// </summary>
public interface IIntegrator
{
    string DisplayName { get; }

    void Step(
        IReadOnlyList<CustomBody2D> bodies,
        float time,
        float deltaTime,
        IForceEvaluator forceEvaluator);
}

public abstract class IntegratorBase : IIntegrator
{
    public abstract string DisplayName { get; }

    public abstract void Step(
        IReadOnlyList<CustomBody2D> bodies,
        float time,
        float deltaTime,
        IForceEvaluator forceEvaluator);

    protected static void EnsureSize<T>(ref T[] array, int count)
    {
        if (array == null || array.Length != count)
        {
            array = new T[count];
        }
    }

    protected static void CaptureStates(
        IReadOnlyList<CustomBody2D> bodies,
        BodyState[] states)
    {
        for (int i = 0; i < bodies.Count; i++)
        {
            states[i] = BodyState.FromBody(bodies[i]);
        }
    }

    protected static void ApplyStates(
        IReadOnlyList<CustomBody2D> bodies,
        BodyState[] states)
    {
        for (int i = 0; i < bodies.Count; i++)
        {
            states[i].ApplyTo(bodies[i]);
        }
    }

    protected static void EvaluateDerivatives(
        IReadOnlyList<CustomBody2D> bodies,
        BodyState[] states,
        float time,
        IForceEvaluator forceEvaluator,
        Vector2[] linearAccelerations,
        float[] angularAccelerations,
        BodyDerivative[] derivatives)
    {
        forceEvaluator.Evaluate(
            bodies,
            states,
            time,
            linearAccelerations,
            angularAccelerations);

        for (int i = 0; i < bodies.Count; i++)
        {
            CustomBody2D body = bodies[i];
            if (body.isStatic)
            {
                derivatives[i] = default;
                continue;
            }

            derivatives[i] = new BodyDerivative
            {
                position = states[i].velocity,
                velocity = linearAccelerations[i],
                rotationDegrees = body.canRotate
                    ? states[i].angularVelocity * Mathf.Rad2Deg
                    : 0f,
                angularVelocity = body.canRotate ? angularAccelerations[i] : 0f
            };
        }
    }

    protected static BodyState AddDerivative(
        BodyState state,
        BodyDerivative derivative,
        float scale)
    {
        state.position += derivative.position * scale;
        state.velocity += derivative.velocity * scale;
        state.rotationDegrees += derivative.rotationDegrees * scale;
        state.angularVelocity += derivative.angularVelocity * scale;
        return state;
    }
}

public sealed class ExplicitEuler : IntegratorBase
{
    private BodyState[] states;
    private Vector2[] linearAccelerations;
    private float[] angularAccelerations;

    public override string DisplayName => "Explicit Euler";

    public override void Step(
        IReadOnlyList<CustomBody2D> bodies,
        float time,
        float deltaTime,
        IForceEvaluator forceEvaluator)
    {
        int count = bodies.Count;
        EnsureSize(ref states, count);
        EnsureSize(ref linearAccelerations, count);
        EnsureSize(ref angularAccelerations, count);

        CaptureStates(bodies, states);
        forceEvaluator.Evaluate(
            bodies,
            states,
            time,
            linearAccelerations,
            angularAccelerations);

        for (int i = 0; i < count; i++)
        {
            CustomBody2D body = bodies[i];
            if (body.isStatic) continue;

            BodyState state = states[i];
            state.position += state.velocity * deltaTime;
            state.velocity += linearAccelerations[i] * deltaTime;

            if (body.canRotate)
            {
                state.rotationDegrees += state.angularVelocity * Mathf.Rad2Deg * deltaTime;
                state.angularVelocity += angularAccelerations[i] * deltaTime;
            }

            states[i] = state;
        }

        ApplyStates(bodies, states);
    }
}

public sealed class SymplecticEuler : IntegratorBase
{
    private BodyState[] states;
    private Vector2[] linearAccelerations;
    private float[] angularAccelerations;

    public override string DisplayName => "Symplectic Euler";

    public override void Step(
        IReadOnlyList<CustomBody2D> bodies,
        float time,
        float deltaTime,
        IForceEvaluator forceEvaluator)
    {
        int count = bodies.Count;
        EnsureSize(ref states, count);
        EnsureSize(ref linearAccelerations, count);
        EnsureSize(ref angularAccelerations, count);

        CaptureStates(bodies, states);
        forceEvaluator.Evaluate(
            bodies,
            states,
            time,
            linearAccelerations,
            angularAccelerations);

        for (int i = 0; i < count; i++)
        {
            CustomBody2D body = bodies[i];
            if (body.isStatic) continue;

            BodyState state = states[i];
            state.velocity += linearAccelerations[i] * deltaTime;
            state.position += state.velocity * deltaTime;

            if (body.canRotate)
            {
                state.angularVelocity += angularAccelerations[i] * deltaTime;
                state.rotationDegrees += state.angularVelocity * Mathf.Rad2Deg * deltaTime;
            }

            states[i] = state;
        }

        ApplyStates(bodies, states);
    }
}

/// <summary>
/// Velocity Verlet. It evaluates acceleration at both ends of the step and
/// retains an explicit velocity, which makes trajectory and energy logging
/// straightforward.
/// </summary>
public sealed class VerletIntegrator : IntegratorBase
{
    private BodyState[] currentStates;
    private BodyState[] predictedStates;
    private Vector2[] startLinearAccelerations;
    private Vector2[] endLinearAccelerations;
    private float[] startAngularAccelerations;
    private float[] endAngularAccelerations;

    public override string DisplayName => "Velocity Verlet";

    public override void Step(
        IReadOnlyList<CustomBody2D> bodies,
        float time,
        float deltaTime,
        IForceEvaluator forceEvaluator)
    {
        int count = bodies.Count;
        EnsureSize(ref currentStates, count);
        EnsureSize(ref predictedStates, count);
        EnsureSize(ref startLinearAccelerations, count);
        EnsureSize(ref endLinearAccelerations, count);
        EnsureSize(ref startAngularAccelerations, count);
        EnsureSize(ref endAngularAccelerations, count);

        CaptureStates(bodies, currentStates);
        forceEvaluator.Evaluate(
            bodies,
            currentStates,
            time,
            startLinearAccelerations,
            startAngularAccelerations);

        float halfDeltaTimeSquared = 0.5f * deltaTime * deltaTime;

        for (int i = 0; i < count; i++)
        {
            CustomBody2D body = bodies[i];
            BodyState state = currentStates[i];

            if (!body.isStatic)
            {
                state.position += state.velocity * deltaTime
                    + startLinearAccelerations[i] * halfDeltaTimeSquared;

                // Estimated end velocity is supplied to velocity-dependent
                // force evaluators. The final velocity is corrected below.
                state.velocity += startLinearAccelerations[i] * deltaTime;

                if (body.canRotate)
                {
                    state.rotationDegrees +=
                        state.angularVelocity * Mathf.Rad2Deg * deltaTime
                        + startAngularAccelerations[i] * Mathf.Rad2Deg * halfDeltaTimeSquared;
                    state.angularVelocity += startAngularAccelerations[i] * deltaTime;
                }
            }

            predictedStates[i] = state;
        }

        forceEvaluator.Evaluate(
            bodies,
            predictedStates,
            time + deltaTime,
            endLinearAccelerations,
            endAngularAccelerations);

        for (int i = 0; i < count; i++)
        {
            CustomBody2D body = bodies[i];
            if (body.isStatic) continue;

            BodyState finalState = predictedStates[i];
            finalState.velocity = currentStates[i].velocity
                + 0.5f * (startLinearAccelerations[i] + endLinearAccelerations[i]) * deltaTime;

            if (body.canRotate)
            {
                finalState.angularVelocity = currentStates[i].angularVelocity
                    + 0.5f * (startAngularAccelerations[i] + endAngularAccelerations[i]) * deltaTime;
            }

            predictedStates[i] = finalState;
        }

        ApplyStates(bodies, predictedStates);
    }
}

public sealed class RungeKutta4 : IntegratorBase
{
    private BodyState[] initialStates;
    private BodyState[] stageStates;
    private BodyState[] finalStates;
    private BodyDerivative[] k1;
    private BodyDerivative[] k2;
    private BodyDerivative[] k3;
    private BodyDerivative[] k4;
    private Vector2[] linearAccelerations;
    private float[] angularAccelerations;

    public override string DisplayName => "Runge-Kutta 4";

    public override void Step(
        IReadOnlyList<CustomBody2D> bodies,
        float time,
        float deltaTime,
        IForceEvaluator forceEvaluator)
    {
        int count = bodies.Count;
        EnsureWorkspace(count);
        CaptureStates(bodies, initialStates);

        EvaluateDerivatives(
            bodies,
            initialStates,
            time,
            forceEvaluator,
            linearAccelerations,
            angularAccelerations,
            k1);

        FillStageStates(initialStates, k1, 0.5f * deltaTime, stageStates);
        EvaluateDerivatives(
            bodies,
            stageStates,
            time + 0.5f * deltaTime,
            forceEvaluator,
            linearAccelerations,
            angularAccelerations,
            k2);

        FillStageStates(initialStates, k2, 0.5f * deltaTime, stageStates);
        EvaluateDerivatives(
            bodies,
            stageStates,
            time + 0.5f * deltaTime,
            forceEvaluator,
            linearAccelerations,
            angularAccelerations,
            k3);

        FillStageStates(initialStates, k3, deltaTime, stageStates);
        EvaluateDerivatives(
            bodies,
            stageStates,
            time + deltaTime,
            forceEvaluator,
            linearAccelerations,
            angularAccelerations,
            k4);

        float scale = deltaTime / 6f;
        for (int i = 0; i < count; i++)
        {
            if (bodies[i].isStatic)
            {
                finalStates[i] = initialStates[i];
                continue;
            }

            BodyState state = initialStates[i];
            state.position += scale * (
                k1[i].position
                + 2f * k2[i].position
                + 2f * k3[i].position
                + k4[i].position);
            state.velocity += scale * (
                k1[i].velocity
                + 2f * k2[i].velocity
                + 2f * k3[i].velocity
                + k4[i].velocity);
            state.rotationDegrees += scale * (
                k1[i].rotationDegrees
                + 2f * k2[i].rotationDegrees
                + 2f * k3[i].rotationDegrees
                + k4[i].rotationDegrees);
            state.angularVelocity += scale * (
                k1[i].angularVelocity
                + 2f * k2[i].angularVelocity
                + 2f * k3[i].angularVelocity
                + k4[i].angularVelocity);
            finalStates[i] = state;
        }

        ApplyStates(bodies, finalStates);
    }

    private void EnsureWorkspace(int count)
    {
        EnsureSize(ref initialStates, count);
        EnsureSize(ref stageStates, count);
        EnsureSize(ref finalStates, count);
        EnsureSize(ref k1, count);
        EnsureSize(ref k2, count);
        EnsureSize(ref k3, count);
        EnsureSize(ref k4, count);
        EnsureSize(ref linearAccelerations, count);
        EnsureSize(ref angularAccelerations, count);
    }

    private static void FillStageStates(
        BodyState[] initial,
        BodyDerivative[] derivative,
        float scale,
        BodyState[] destination)
    {
        for (int i = 0; i < initial.Length; i++)
        {
            destination[i] = AddDerivative(initial[i], derivative[i], scale);
        }
    }
}
