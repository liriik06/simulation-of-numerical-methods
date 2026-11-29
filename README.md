# Simulation of Numerical Methods

[English](README.md) | [Русский](README.ru.md)

A Unity-based 2D physics simulation prototype for studying and comparing numerical integration methods used to calculate motion in real-time simulations.

**Repository:** [github.com/liriik06/simulation-of-numerical-methods](https://github.com/liriik06/simulation-of-numerical-methods)

## Table of contents

- [Overview](#overview)
- [Research context](#research-context)
- [Features](#features)
- [Numerical integration methods](#numerical-integration-methods)
- [Project architecture](#project-architecture)
- [Requirements](#requirements)
- [Getting started: source project](#getting-started-source-project)
- [Running an experiment](#running-an-experiment)
- [CSV output](#csv-output)
- [Trajectory visualization](#trajectory-visualization)
- [Building and downloading the application](#building-and-downloading-the-application)
- [Limitations and further development](#limitations-and-further-development)
- [Contributing](#contributing)
- [Research citation](#research-citation)
- [Author](#author)
- [License](#license)

## Overview

The project provides a small custom 2D physics environment in which different numerical integration methods can be selected and evaluated under the same simulation conditions. It calculates the motion and interaction of bodies, records selected physical quantities, and exports experiment data to CSV for further analysis.

The repository is intended for:

- readers of the associated research paper who want to reproduce the experiments;
- students and researchers exploring numerical integration in physical simulations;
- developers interested in studying or extending a simple custom 2D physics system.

This is an experimental prototype rather than a replacement for Unity's built-in physics engine or a production-ready general-purpose physics package.

## Research context

The project was created as part of research for a paper provisionally titled:

> **«Моделирование движения и взаимодействия объектов в двумерных симуляциях реального времени»**  
> *Modeling the Motion and Interaction of Objects in Real-Time 2D Simulations*

The paper is being prepared for submission to the **XVIII International Scientific and Practical Conference of Students, Postgraduate Students and Young Scientists**:

**«ИНФОРМАТИКА, МОДЕЛИРОВАНИЕ, АВТОМАТИЗАЦИЯ ПРОЕКТИРОВАНИЯ» (ИМАП-2026)**, Ulyanovsk, Russia, 2026.

The paper has not yet been submitted. The conference date is not specified here because it has not been confirmed.

## Features

### 2D physical bodies

- Circle, rectangle and triangle body shapes.
- Static and dynamic bodies with configurable mass.
- Translational and rotational motion.
- Accumulated forces and torques.
- Configurable gravity.

### Collisions and constraints

- Circle-circle, polygon-polygon and circle-polygon collision detection.
- Separating Axis Theorem (SAT) for polygon collision tests.
- Collision filtering through layers and bit masks.
- Collision response with linear and angular impulses.
- Rope constraints, which prevent connected bodies from moving farther apart than the configured length.
- Rigid-rod constraints, which maintain an approximately fixed distance between connected bodies.
- Connections can be made between two bodies or between a body and a fixed world-space anchor.

### Experiment controls and diagnostics

- Select the integration method from the menu.
- Select a simulation scene.
- Set the experiment duration (from 5 seconds to 3600 seconds in the current menu).
- Choose an output directory for CSV files.
- Enable trajectory recording for individual objects.
- Record kinetic, gravitational potential and mechanical energy.
- Measure energy changes caused by integration, collision resolution and rope/rod constraints separately.

### Visualization

- Build 3D space-time trajectories with axes `x`, `t` and `y`.
- Display several tracked objects in one plot.
- Mark the beginning and end of each trajectory.
- Switch between the X-T, X-Y and T-Y projections.
- Save plots as PNG, SVG or PDF.
- Save the last camera orientation between plotter sessions.

## Numerical integration methods

The following methods are available in the simulation menu:

| Method | Implementation | Formal order | Notes |
|---|---|---:|---|
| Explicit Euler | `ExplicitEuler` | 1 | Updates position using the current velocity, then updates velocity. |
| Symplectic Euler | `SymplecticEuler` | 1 | Updates velocity first and uses the updated velocity to advance position. |
| Velocity Verlet | `VerletIntegrator` | 2 | Evaluates acceleration at the beginning and estimated end of the step. |
| Runge-Kutta 4 | `RungeKutta4` | 4 | Uses four derivative evaluations per integration step. |

The formal order describes the integration method for a sufficiently smooth system of differential equations. The observed accuracy and energy behaviour of the complete simulation also depend on the time step, force model, collision response and constraint correction.

## Project architecture

The main components are separated by responsibility:

| Component | Responsibility |
|---|---|
| `SimulationMenuController` | Reads the user's experiment settings, starts a selected scene and launches the plotter. |
| `SimulationSessionSettings` | Stores and transfers experiment settings between scenes. |
| `PhysicsObject` | Unity component that creates a physics body from Inspector settings and synchronizes its visual Transform with the simulation state. |
| `CustomBody2D` | Stores a body's physical state, geometry, mass, forces and rotational properties. |
| `RopeJoint` | Describes a rope or rigid-rod connection between bodies or a body and a world anchor. |
| `PhysicsWorld` | Coordinates integration, force evaluation, collision handling, constraints, energy diagnostics and trajectory recording. |
| `IIntegrator` implementations | Advance body states using the selected numerical method. |
| `TrajectoryRecorder` | Writes tracked body states and energy diagnostics to CSV. |
| `plot_trajectory_3d.py` | Reads the CSV data and displays 3D trajectories using Matplotlib. |

### Repository layout

The repository contains the Unity project and the external plotting tools. The main top-level directories are:

```text
.
├── Assets/             # Unity scenes, scripts and project assets
├── Packages/           # Unity package manifest and package lock
├── ProjectSettings/    # Unity project settings
├── Screenshots/        # Project screenshots
├── Tools/              # Python trajectory plotter and its launcher
├── .gitignore
└── README.md
```

The exact contents of `Assets/` may change as the project develops. Unity package dependencies are declared in `Packages/manifest.json`.

## Requirements

### Unity project

- **Unity Editor 6000.5.1f1** (the version recorded in `ProjectSettings/ProjectVersion.txt`).
- Unity Hub to install and open the project.
- A desktop platform supported by the selected Unity Editor/build target.

### Python trajectory plotter

- Python 3. The current development setup has been tested with **Python 3.13**.
- `matplotlib` (listed in `Tools/requirements.txt`).
- A Python installation with Tk support (`tkinter`) for the interactive CSV file-selection dialog.

The supplied `.bat` launcher is intended for Windows. It first looks for a virtual environment at `.venv` next to the `Tools` directory. If that environment does not exist, it falls back to the `python` command available on `PATH`.

## Getting started: source project

### 1. Clone the repository

```bash
git clone https://github.com/liriik06/simulation-of-numerical-methods.git
cd simulation-of-numerical-methods
```

### 2. Open the Unity project

1. Open Unity Hub.
2. Add the cloned project (select the directory containing `Assets`, `Packages` and `ProjectSettings`).
3. Open it with **Unity 6000.5.1f1**.
4. Allow Unity to import assets and resolve packages from `Packages/manifest.json`.

### 3. Set up Python

From the repository root, create a local virtual environment and install the plotter dependency:

```powershell
py -3 -m venv .venv
.\.venv\Scripts\python.exe -m pip install --upgrade pip
.\.venv\Scripts\python.exe -m pip install -r Tools\requirements.txt
```

The `.venv` directory is intentionally excluded from Git. Each developer should create their own environment. The `Tools/plot_trajectory_3d.bat` launcher will use this environment automatically when it is present.

If you prefer not to use a virtual environment, install the dependency into the Python interpreter that the `python` command on `PATH` resolves to:

```powershell
python -m pip install -r Tools\requirements.txt
```

Make sure that the same interpreter is used when the plotter is launched.

### 4. Check the scenes included in the build

Open **File > Build Profiles** (or **Build Settings**, depending on the Unity interface) and make sure the menu scene and the experiment scenes you want to run are included in the build scene list.

The current menu controller discovers scenes from the build scene list and excludes the currently active scene from the experiment dropdown. The menu returns to `SampleScene` after an experiment finishes. One experiment scene referenced by the project is `PendulumOnANonElasticRopeScene`.

### 5. Run from the Editor

Open `SampleScene` and enter Play Mode. Select an experiment scene, an integration method, the duration and an output directory in the menu, then start the simulation.

## Running an experiment

1. Open the menu scene (`SampleScene`).
2. Choose a simulation scene from the scene dropdown.
3. Choose one of the four integration methods.
4. Set the experiment duration using the slider.
5. Choose the directory in which CSV files should be saved.
6. Press **Start**.
7. When the configured simulated time is reached, the experiment is saved and the application loads `SampleScene` again.

To record a particular object, enable **Track Trajectory** (`trackTrajectory`) on its `PhysicsObject` component. If `trajectoryLabel` is empty, the GameObject name is used as the object's name in the CSV file.

Only objects with trajectory tracking enabled are written to the trajectory data rows. The recorder also writes the selected integration method and experiment settings as metadata columns.

## CSV output

The CSV recorder stores one row per tracked object per recorded sample. The output includes:

- simulation time and final world-space body coordinates (`time_s`, `x`, `y`);
- object name and integration method (`object`, `method`, `method_display_name`);
- experiment settings such as fixed time step, duration and enabled constraints;
- position immediately after integration (`integrated_x`, `integrated_y`);
- position correction applied after integration (`correction_x`, `correction_y`, `correction_distance`);
- linear velocity;
- per-body kinetic, gravitational potential and mechanical energy;
- world mechanical energy before and after integration, collision resolution and rope/rod constraint resolution;
- energy deltas attributed to the integrator and constraint phases.

**Coordinate columns:** `x` and `y` contain the body's position after collision and rope/rod constraint processing. `integrated_x` and `integrated_y` contain its position immediately after the numerical integration step, before those corrections. This makes it possible to distinguish the integrator result from the final constrained state.

The recorder writes a delimiter directive (`sep=...`) at the beginning of the file and uses the current operating-system culture for numeric formatting. The Python plotter detects the delimiter and accepts decimal commas as well as decimal points.

## Trajectory visualization

The plotter is located in `Tools/`:

- `plot_trajectory_3d.py` — Python visualization script;
- `plot_trajectory_3d.bat` — Windows launcher;
- `requirements.txt` — Python dependencies.

### Open the plotter from Unity

Press the plotter button in the menu. On Windows, Unity starts `plot_trajectory_3d.bat` and passes the currently selected output directory as the initial folder for the CSV selection dialog.

### Open the plotter manually

From the repository root:

```powershell
Tools\plot_trajectory_3d.bat
```

Or run the Python script directly:

```powershell
.\.venv\Scripts\python.exe Tools\plot_trajectory_3d.py
```

### Useful command-line options

```powershell
# List object names and sample counts in a CSV file
.\.venv\Scripts\python.exe Tools\plot_trajectory_3d.py path\to\experiment.csv --list-objects

# Plot only one object
.\.venv\Scripts\python.exe Tools\plot_trajectory_3d.py path\to\experiment.csv --object "Ball"

# Save a plot without opening an interactive window
.\.venv\Scripts\python.exe Tools\plot_trajectory_3d.py path\to\experiment.csv --save results\trajectory.png --no-show
```

The 3D plot uses `x` for the first axis, time for the second axis and `y` for the third axis. The plotter provides buttons for the X-T, X-Y and T-Y projections. The camera orientation is saved to `Tools/camera_config.json` when the plot window closes.

## Building and downloading the application

### Build from the Unity Editor

Build the project for Windows using Unity's build interface. The post-build script `CopyToolsToBuild.cs` copies the repository's `Tools/` directory next to the generated executable, so the plotter files are present in the build output.

Keep the build folder structure intact. In particular, do not separate the executable from its accompanying `*_Data` directory or the copied `Tools/` directory.

### Download a prebuilt build

Prebuilt application archives are intended to be published on the repository's [GitHub Releases page](https://github.com/liriik06/simulation-of-numerical-methods/releases). When a release is available:

1. Download and extract the complete archive to a writable folder.
2. Install Python 3 if it is not already installed.
3. Open a terminal in the extracted build directory (the directory containing the `.exe` and `Tools/`).
4. Create a virtual environment and install the plotter dependency:

   ```powershell
   py -3 -m venv .venv
   .\.venv\Scripts\python.exe -m pip install --upgrade pip
   .\.venv\Scripts\python.exe -m pip install -r Tools\requirements.txt
   ```

5. Launch the application executable.

The plotter launcher detects the `.venv` directory next to `Tools` and uses its Python interpreter. Python and the Matplotlib dependency are currently separate prerequisites; they are not bundled into the Unity build archive.

## Limitations and further development

This project is a research prototype intended to make the implemented methods and experiment data accessible. It is complete with respect to its original scope, but its architecture can be extended.

Known scope limitations include:

- The simulation is two-dimensional and currently provides circles, rectangles and triangles as body shapes.
- Rope and rigid-rod connections are implemented as distance constraints rather than as deformable, massive rope models. Connections currently use body positions (centres) rather than configurable local attachment points.
- Collision and constraint corrections are separate from the numerical integration step and can themselves change the system's mechanical energy. The CSV diagnostics record these phases separately.
- The current `PhysicsWorld` force evaluator uses gravity and accumulated body forces/torques. State-dependent forces (for example, drag depending on velocity or a spring depending on position) require extending the force evaluation logic so that it uses the intermediate states supplied by the integrators.
- The project has not been presented as a validated, production-ready physics engine. Results should be interpreted in the context of the implemented model and its numerical limitations.

Possible extensions include additional integration methods, more physical models and constraints, a scene editor tailored to experiments, and expanded analysis tools.

## Contributing

The project is not planned for active feature development by the author, as the original research task is considered complete. However, contributions from the community are welcome.

You can:

- open an [issue](https://github.com/liriik06/simulation-of-numerical-methods/issues) to report a problem or suggest an improvement;
- submit a pull request with a fix, documentation improvement or extension;
- propose additional numerical methods, physical models or experiment scenes.

For substantial changes, please describe the motivation and the experiment or test case used to verify the change.

## Research citation

If you use this repository in an academic or educational work, please cite the software repository and include the paper reference separately when the paper becomes available.

```bibtex
@software{abramov_simulation_of_numerical_methods,
  author  = {Abramov, Kirill Mikhailovich},
  title   = {Simulation of Numerical Methods},
  year    = {2026},
  url     = {https://github.com/liriik06/simulation-of-numerical-methods}
}
```

## Author

**Kirill Mikhailovich Abramov** (Абрамов Кирилл Михайлович)  
GitHub: [@liriik06](https://github.com/liriik06)  
Student group: **432027**  
Ulyanovsk State Technical University (UlSTU)  
32 Severny Venets Street, Ulyanovsk, Russia

## License

This project is distributed under the [MIT License](LICENSE).
