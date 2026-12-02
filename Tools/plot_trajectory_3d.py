#!/usr/bin/env python3
"""Plot 3D trajectories and analyse the recorded mechanical-energy balance."""

from __future__ import annotations

import argparse
import csv
import json
import math
import os
import sys
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable


# === НАСТРОЙКА ПРЕДПОЧТИТЕЛЬНОЙ ПАПКИ ДЛЯ CSV ===
# Укажите желаемый путь, например: Path(r"C:\MySimulations") или Path("/home/user/data")
# Если оставить None, папка будет выбираться динамически (например, папка со скриптом)
PREFERRED_CSV_DIR: Path | None = None
# ===============================================


TIME_COLUMNS = ("time_s", "t_s", "time", "t")
X_COLUMNS = ("x", "constrained_x", "position_x", "integrated_x")
Y_COLUMNS = ("y", "constrained_y", "position_y", "integrated_y")
OBJECT_COLUMNS = ("object", "body", "name")
METHOD_COLUMNS = ("method_display_name", "method")

# Эти поля необходимы для разделения энергетических изменений по этапам.
ENERGY_COLUMNS = {
    "actual_energy": "world_energy_after_rope_constraints",
    "integrator_delta": "integrator_energy_delta",
    "collision_delta": "collision_energy_delta",
    "rope_position_delta": "rope_position_energy_delta",
    "rope_velocity_delta": "rope_velocity_energy_delta",
    "fixed_delta_time": "fixed_delta_time_s",
}

CONFIG_FILE_NAME = "camera_config.json"
DEFAULT_ELEVATION = 24.0
DEFAULT_AZIMUTH = -58.0


@dataclass(frozen=True)
class Sample:
    time: float
    x: float
    y: float


@dataclass(frozen=True)
class EnergySample:
    """World-wide energy data for one physical timestep (not one object)."""

    time: float
    actual_energy: float
    integrator_delta: float
    collision_delta: float
    rope_position_delta: float
    rope_velocity_delta: float


@dataclass(frozen=True)
class TrajectoryData:
    trajectories: dict[str, list[Sample]]
    method_name: str | None
    energy_samples: list[EnergySample] | None
    energy_fixed_delta_time: float | None
    energy_unavailable_reason: str | None


@dataclass(frozen=True)
class EnergyAnalysis:
    samples: list[EnergySample]
    fixed_delta_time: float | None
    correction_valid: bool
    warning: str | None
    actual_energy: list[float]
    corrected_energy: list[float] | None
    cumulative_integrator: list[float] | None
    cumulative_collision: list[float] | None
    cumulative_rope_position: list[float] | None
    cumulative_rope_velocity: list[float] | None
    max_balance_residual: float | None


def get_config_path() -> Path:
    return Path(__file__).resolve().parent / CONFIG_FILE_NAME


def load_camera_settings() -> tuple[float, float]:
    config_path = get_config_path()
    elev, azim = DEFAULT_ELEVATION, DEFAULT_AZIMUTH
    if config_path.is_file():
        try:
            data = json.loads(config_path.read_text(encoding="utf-8"))
            if "elevation" in data:
                elev = float(data["elevation"])
            if "azimuth" in data:
                azim = float(data["azimuth"])
        except Exception:
            pass
    return elev, azim


def save_camera_settings(elev: float, azim: float) -> None:
    config_path = get_config_path()
    try:
        config_path.write_text(
            json.dumps({"elevation": elev, "azimuth": azim}, indent=2, ensure_ascii=False),
            encoding="utf-8",
        )
    except Exception:
        pass


def parse_arguments() -> argparse.Namespace:
    default_elev, default_azim = load_camera_settings()
    parser = argparse.ArgumentParser(
        description=(
            "Построить 3D-траекторию x-t-y и, если CSV содержит диагностику, "
            "проанализировать энергетический баланс."
        )
    )
    parser.add_argument(
        "csv_file",
        nargs="?",
        type=Path,
        help="CSV-файл. Если путь не указан, откроется диалог выбора файла.",
    )
    parser.add_argument(
        "--object",
        dest="objects",
        action="append",
        help="Построить только указанный объект. Можно передать несколько раз.",
    )
    parser.add_argument(
        "--initial-directory",
        type=Path,
        help=(
            "Папка, которая будет открыта первой в диалоге выбора CSV. "
            "Меню Unity передаёт сюда выбранную пользователем папку сохранения."
        ),
    )
    parser.add_argument(
        "--list-objects",
        action="store_true",
        help="Показать имена объектов в CSV и завершить работу.",
    )
    parser.add_argument("--title", help="Пользовательский заголовок 3D-графика.")
    parser.add_argument(
        "--save",
        type=Path,
        help="Сохранить график траектории в PNG, SVG или PDF.",
    )
    parser.add_argument(
        "--save-energy",
        type=Path,
        help="Сохранить график энергетического анализа в PNG, SVG или PDF.",
    )
    parser.add_argument(
        "--energy-only",
        action="store_true",
        help="Построить только энергетический анализ, не открывая 3D-траекторию.",
    )
    parser.add_argument(
        "--no-energy-analysis",
        action="store_true",
        help="Не строить график энергетического анализа.",
    )
    parser.add_argument(
        "--no-show",
        action="store_true",
        help="Не открывать интерактивные окна. Используется вместе с --save/--save-energy.",
    )
    parser.add_argument(
        "--elevation",
        type=float,
        default=default_elev,
        help=f"Высота камеры в градусах (по умолчанию: {default_elev}).",
    )
    parser.add_argument(
        "--azimuth",
        type=float,
        default=default_azim,
        help=f"Азимут камеры в градусах (по умолчанию: {default_azim}).",
    )
    return parser.parse_args()


def choose_csv_file(initial_directory: Path | None = None) -> Path:
    try:
        from tkinter import Tk, filedialog
    except ImportError as error:
        raise RuntimeError(
            "Не удалось открыть диалог выбора файла. Передайте путь к CSV аргументом."
        ) from error

    # Приоритет: аргумент от меню Unity, переменная окружения, ручная настройка.
    initial_dir = ""
    environment_directory = os.environ.get("SIMULATION_CSV_DIR")
    candidates = (
        initial_directory,
        Path(environment_directory) if environment_directory else None,
        PREFERRED_CSV_DIR,
    )
    for candidate in candidates:
        if candidate is None:
            continue
        resolved_candidate = candidate.expanduser().resolve()
        if resolved_candidate.is_dir():
            initial_dir = str(resolved_candidate)
            break

    root = Tk()
    root.withdraw()
    root.update()
    selected = filedialog.askopenfilename(
        title="Выберите CSV с траекторией",
        initialdir=initial_dir if initial_dir else None,
        filetypes=(("CSV files", "*.csv"), ("All files", "*.*")),
    )
    root.destroy()

    if not selected:
        raise RuntimeError("Файл не выбран.")

    return Path(selected)


def detect_delimiter(lines: list[str]) -> tuple[str, int]:
    if lines and lines[0].lower().startswith("sep=") and len(lines[0]) >= 5:
        return lines[0][4], 1

    sample = "\n".join(lines[:20])
    try:
        dialect = csv.Sniffer().sniff(sample, delimiters=";,\t")
        return dialect.delimiter, 0
    except csv.Error:
        counts = {
            delimiter: sum(line.count(delimiter) for line in lines[:20])
            for delimiter in (";", ",", "\t")
        }
        delimiter = max(counts, key=counts.get)
        if counts[delimiter] == 0:
            raise ValueError("Не удалось определить разделитель столбцов CSV.")
        return delimiter, 0


def normalized_columns(values: Iterable[str]) -> list[str]:
    return [value.strip().lower() for value in values]


def find_header_line(lines: list[str], delimiter: str, start_index: int) -> int:
    for index in range(start_index, len(lines)):
        columns = normalized_columns(next(csv.reader([lines[index]], delimiter=delimiter)))
        if (
            any(name in columns for name in TIME_COLUMNS)
            and any(name in columns for name in X_COLUMNS)
            and any(name in columns for name in Y_COLUMNS)
        ):
            return index

    raise ValueError(
        "В CSV не найдены столбцы времени и координат. "
        "Ожидались time_s/x/y или старые time/constrained_x/constrained_y."
    )


def resolve_column(fieldnames: list[str], candidates: tuple[str, ...]) -> str | None:
    by_normalized_name = {name.strip().lower(): name for name in fieldnames}
    for candidate in candidates:
        if candidate in by_normalized_name:
            return by_normalized_name[candidate]
    return None


def parse_number(value: str | None, column: str, line_number: int) -> float:
    text = (value or "").strip().replace("\u00a0", "").replace(" ", "")
    if not text:
        raise ValueError(f"Строка {line_number}: пустое значение в столбце {column}.")

    if "," in text and "." in text:
        if text.rfind(",") > text.rfind("."):
            text = text.replace(".", "").replace(",", ".")
        else:
            text = text.replace(",", "")
    elif "," in text:
        text = text.replace(",", ".")

    try:
        number = float(text)
    except ValueError as error:
        raise ValueError(
            f"Строка {line_number}: {value!r} не является числом в столбце {column}."
        ) from error

    if not math.isfinite(number):
        raise ValueError(
            f"Строка {line_number}: недопустимое значение {value!r} в столбце {column}."
        )

    return number


def _energy_sample_values(sample: EnergySample) -> tuple[float, ...]:
    return (
        sample.actual_energy,
        sample.integrator_delta,
        sample.collision_delta,
        sample.rope_position_delta,
        sample.rope_velocity_delta,
    )


def deduplicate_energy_rows(
    rows: list[tuple[EnergySample, float]],
) -> tuple[list[EnergySample], float]:
    """Remove repeated world-wide diagnostics written once per tracked body."""
    rows.sort(key=lambda item: item[0].time)
    groups: list[list[tuple[EnergySample, float]]] = []
    time_tolerance = 1e-8

    for item in rows:
        if not groups or abs(item[0].time - groups[-1][0][0].time) > time_tolerance:
            groups.append([item])
        else:
            groups[-1].append(item)

    unique_samples: list[EnergySample] = []
    fixed_delta_values: list[float] = []

    for group in groups:
        reference_sample, reference_fixed_dt = group[0]
        fixed_delta_values.append(reference_fixed_dt)

        for candidate_sample, candidate_fixed_dt in group[1:]:
            for left, right in zip(
                _energy_sample_values(reference_sample),
                _energy_sample_values(candidate_sample),
            ):
                tolerance = max(1e-7, 1e-7 * max(abs(left), abs(right)))
                if abs(left - right) > tolerance:
                    raise ValueError(
                        "Мировые энергетические показатели отличаются между объектами "
                        f"в момент t={reference_sample.time:.9g} с. "
                        "Нельзя безопасно удалить повторяющиеся строки."
                    )

            dt_tolerance = max(1e-8, 1e-7 * max(reference_fixed_dt, candidate_fixed_dt))
            if abs(reference_fixed_dt - candidate_fixed_dt) > dt_tolerance:
                raise ValueError(
                    "В строках одного временного шага различается fixed_delta_time_s."
                )

        unique_samples.append(reference_sample)

    reference_dt = fixed_delta_values[0]
    dt_tolerance = max(1e-8, 1e-6 * abs(reference_dt))
    if any(abs(value - reference_dt) > dt_tolerance for value in fixed_delta_values):
        raise ValueError("В CSV меняется fixed_delta_time_s; автоматическая проверка шагов неоднозначна.")

    return unique_samples, reference_dt


def read_trajectory(path: Path) -> TrajectoryData:
    if not path.is_file():
        raise FileNotFoundError(f"CSV-файл не найден: {path}")

    lines = path.read_text(encoding="utf-8-sig").splitlines()
    if not lines:
        raise ValueError("CSV-файл пуст.")

    delimiter, start_index = detect_delimiter(lines)
    header_index = find_header_line(lines, delimiter, start_index)
    reader = csv.DictReader(lines[header_index:], delimiter=delimiter)
    fieldnames = reader.fieldnames or []

    time_column = resolve_column(fieldnames, TIME_COLUMNS)
    x_column = resolve_column(fieldnames, X_COLUMNS)
    y_column = resolve_column(fieldnames, Y_COLUMNS)
    object_column = resolve_column(fieldnames, OBJECT_COLUMNS)
    method_column = resolve_column(fieldnames, METHOD_COLUMNS)

    if time_column is None or x_column is None or y_column is None:
        raise ValueError("CSV не содержит обязательные столбцы времени, x и y.")

    energy_column_names = {
        key: resolve_column(fieldnames, (column_name,))
        for key, column_name in ENERGY_COLUMNS.items()
    }
    missing_energy_columns = [
        ENERGY_COLUMNS[key]
        for key, resolved in energy_column_names.items()
        if resolved is None
    ]

    trajectories: defaultdict[str, list[Sample]] = defaultdict(list)
    methods: set[str] = set()
    energy_rows: list[tuple[EnergySample, float]] = []

    for row_offset, row in enumerate(reader, start=1):
        line_number = header_index + row_offset + 1
        if not row or all(not (value or "").strip() for value in row.values()):
            continue

        object_name = (
            (row.get(object_column, "") if object_column else "").strip()
            or "trajectory"
        )
        sample_time = parse_number(row.get(time_column), time_column, line_number)
        sample = Sample(
            time=sample_time,
            x=parse_number(row.get(x_column), x_column, line_number),
            y=parse_number(row.get(y_column), y_column, line_number),
        )
        trajectories[object_name].append(sample)

        if method_column:
            method = (row.get(method_column) or "").strip()
            if method:
                methods.add(method)

        if not missing_energy_columns:
            values = {
                key: parse_number(row.get(column_name), column_name, line_number)
                for key, column_name in energy_column_names.items()
            }
            energy_rows.append(
                (
                    EnergySample(
                        time=sample_time,
                        actual_energy=values["actual_energy"],
                        integrator_delta=values["integrator_delta"],
                        collision_delta=values["collision_delta"],
                        rope_position_delta=values["rope_position_delta"],
                        rope_velocity_delta=values["rope_velocity_delta"],
                    ),
                    values["fixed_delta_time"],
                )
            )

    if not trajectories:
        raise ValueError("В CSV нет строк с траекторией.")

    for samples in trajectories.values():
        samples.sort(key=lambda sample: sample.time)

    method_name = ", ".join(sorted(methods)) if methods else None

    energy_samples: list[EnergySample] | None = None
    energy_fixed_delta_time: float | None = None
    energy_unavailable_reason: str | None = None

    if missing_energy_columns:
        energy_unavailable_reason = (
            "В CSV отсутствуют столбцы энергетической диагностики: "
            + ", ".join(missing_energy_columns)
        )
    else:
        try:
            energy_samples, energy_fixed_delta_time = deduplicate_energy_rows(energy_rows)
        except ValueError as error:
            energy_unavailable_reason = str(error)

    return TrajectoryData(
        trajectories=dict(trajectories),
        method_name=method_name,
        energy_samples=energy_samples,
        energy_fixed_delta_time=energy_fixed_delta_time,
        energy_unavailable_reason=energy_unavailable_reason,
    )


def select_trajectories(
    data: TrajectoryData, requested_objects: list[str] | None
) -> dict[str, list[Sample]]:
    if not requested_objects:
        return data.trajectories

    missing = [name for name in requested_objects if name not in data.trajectories]
    if missing:
        available = ", ".join(data.trajectories)
        raise ValueError(
            f"Объекты не найдены: {', '.join(missing)}. Доступны: {available}."
        )

    return {name: data.trajectories[name] for name in requested_objects}


def build_energy_analysis(data: TrajectoryData) -> EnergyAnalysis | None:
    if data.energy_samples is None:
        return None

    samples = data.energy_samples
    if len(samples) < 2:
        warning = "Для энергетического анализа требуется не менее двух временных выборок."
        actual = [sample.actual_energy for sample in samples]
        return EnergyAnalysis(
            samples=samples,
            fixed_delta_time=data.energy_fixed_delta_time,
            correction_valid=False,
            warning=warning,
            actual_energy=actual,
            corrected_energy=None,
            cumulative_integrator=None,
            cumulative_collision=None,
            cumulative_rope_position=None,
            cumulative_rope_velocity=None,
            max_balance_residual=None,
        )

    fixed_dt = data.energy_fixed_delta_time
    problems: list[str] = []

    if fixed_dt is None or fixed_dt <= 0:
        problems.append("не удалось определить положительный fixed_delta_time_s")
    else:
        time_tolerance = max(1e-6, fixed_dt * 0.05)
        if abs(samples[0].time) > time_tolerance:
            problems.append(
                f"первая запись начинается с t={samples[0].time:.9g} с, а не с t=0"
            )

        gaps: list[tuple[float, float]] = []
        for previous, current in zip(samples, samples[1:]):
            interval = current.time - previous.time
            if interval <= 0:
                problems.append("временные метки не возрастают")
                break
            # Последний шаг может быть короче fixedDeltaTime при точном завершении
            # эксперимента. Более длинный интервал означает пропущенные диагностики.
            if interval > fixed_dt + time_tolerance:
                gaps.append((previous.time, current.time))

        if gaps:
            first_gap = gaps[0]
            problems.append(
                "в CSV есть пропущенные физические шаги между "
                f"t={first_gap[0]:.6g} и t={first_gap[1]:.6g} с; "
                "сумма диагностических приращений будет неполной"
            )

    # Начальная строка должна быть состоянием до выполнения первого шага.
    first_sample = samples[0]
    first_delta_magnitude = max(
        abs(first_sample.integrator_delta),
        abs(first_sample.collision_delta),
        abs(first_sample.rope_position_delta),
        abs(first_sample.rope_velocity_delta),
    )
    if first_delta_magnitude > 1e-7:
        problems.append(
            "в первой записи ненулевые энергетические приращения; "
            "не удаётся однозначно определить начальную энергию"
        )

    actual = [sample.actual_energy for sample in samples]
    if problems:
        return EnergyAnalysis(
            samples=samples,
            fixed_delta_time=fixed_dt,
            correction_valid=False,
            warning="; ".join(problems),
            actual_energy=actual,
            corrected_energy=None,
            cumulative_integrator=None,
            cumulative_collision=None,
            cumulative_rope_position=None,
            cumulative_rope_velocity=None,
            max_balance_residual=None,
        )

    cumulative_integrator: list[float] = []
    cumulative_collision: list[float] = []
    cumulative_rope_position: list[float] = []
    cumulative_rope_velocity: list[float] = []
    corrected_energy: list[float] = []

    integrator_sum = 0.0
    collision_sum = 0.0
    rope_position_sum = 0.0
    rope_velocity_sum = 0.0
    initial_energy = samples[0].actual_energy
    max_balance_residual = 0.0

    for index, sample in enumerate(samples):
        if index > 0:
            integrator_sum += sample.integrator_delta
            collision_sum += sample.collision_delta
            rope_position_sum += sample.rope_position_delta
            rope_velocity_sum += sample.rope_velocity_delta

        cumulative_integrator.append(integrator_sum)
        cumulative_collision.append(collision_sum)
        cumulative_rope_position.append(rope_position_sum)
        cumulative_rope_velocity.append(rope_velocity_sum)

        rope_contribution = rope_position_sum + rope_velocity_sum
        corrected_energy.append(sample.actual_energy - rope_contribution)

        expected_actual_energy = (
            initial_energy
            + integrator_sum
            + collision_sum
            + rope_position_sum
            + rope_velocity_sum
        )
        residual = abs(sample.actual_energy - expected_actual_energy)
        max_balance_residual = max(max_balance_residual, residual)

    return EnergyAnalysis(
        samples=samples,
        fixed_delta_time=fixed_dt,
        correction_valid=True,
        warning=None,
        actual_energy=actual,
        corrected_energy=corrected_energy,
        cumulative_integrator=cumulative_integrator,
        cumulative_collision=cumulative_collision,
        cumulative_rope_position=cumulative_rope_position,
        cumulative_rope_velocity=cumulative_rope_velocity,
        max_balance_residual=max_balance_residual,
    )


def print_energy_summary(analysis: EnergyAnalysis) -> None:
    samples = analysis.samples
    if not samples:
        print("\nЭнергетический анализ: нет данных.")
        return

    initial_energy = analysis.actual_energy[0]
    final_actual_energy = analysis.actual_energy[-1]
    actual_change = final_actual_energy - initial_energy

    print("\n=== ЭНЕРГЕТИЧЕСКИЙ АНАЛИЗ ===")
    print(f"Временной диапазон: {samples[0].time:.6f}–{samples[-1].time:.6f} с")
    print(f"Уникальных временных выборок: {len(samples)}")
    print(f"Начальная механическая энергия: {initial_energy:.9f}")
    print(f"Фактическая конечная энергия:   {final_actual_energy:.9f}")
    print(f"Фактическое изменение энергии: {actual_change:+.9f}")

    if not analysis.correction_valid:
        print("Поправка на верёвочный решатель НЕ рассчитана.")
        print(f"Причина: {analysis.warning}")
        print(
            "Для корректной поправки CSV должен содержать диагностику каждого "
            "физического шага (sampleEveryFixedStep = 1)."
        )
        return

    integrator_total = analysis.cumulative_integrator[-1]
    collision_total = analysis.cumulative_collision[-1]
    rope_position_total = analysis.cumulative_rope_position[-1]
    rope_velocity_total = analysis.cumulative_rope_velocity[-1]
    rope_total = rope_position_total + rope_velocity_total
    corrected_final = analysis.corrected_energy[-1]
    corrected_change = corrected_final - initial_energy

    print("\nНакопленные вклады по этапам:")
    print(f"  Интегратор:                 {integrator_total:+.9f}")
    print(f"  Столкновения:               {collision_total:+.9f}")
    print(f"  Позиционная коррекция:      {rope_position_total:+.9f}")
    print(f"  Скоростная коррекция:       {rope_velocity_total:+.9f}")
    print(f"  Верёвочный решатель всего:  {rope_total:+.9f}")
    print("\nПосле исключения прямого вклада верёвочного решателя:")
    print(f"  Скорректированная энергия:  {corrected_final:.9f}")
    print(f"  Скорректированное изменение:{corrected_change:+.9f}")
    print(
        "  Максимальная невязка энергетического баланса: "
        f"{analysis.max_balance_residual:.9g}"
    )
    print(
        "  Примечание: это диагностическое разложение фактической траектории, "
        "а не восстановленная траектория маятника без верёвки."
    )


def plot_trajectories(
    trajectories: dict[str, list[Sample]],
    method_name: str | None,
    source_path: Path,
    title: str | None,
    save_path: Path | None,
    show: bool,
    elevation: float,
    azimuth: float,
) -> None:
    try:
        import matplotlib.pyplot as plt
        from matplotlib.widgets import Button
    except ModuleNotFoundError as error:
        raise RuntimeError(
            "Не установлена библиотека matplotlib. Выполните: "
            "python -m pip install -r Tools/requirements.txt"
        ) from error

    figure = plt.figure(figsize=(10, 8.5))
    axes = figure.add_subplot(111, projection="3d")
    figure.subplots_adjust(bottom=0.15)
    color_map = plt.get_cmap("tab10")

    for index, (object_name, samples) in enumerate(trajectories.items()):
        times = [sample.time for sample in samples]
        x_values = [sample.x for sample in samples]
        y_values = [sample.y for sample in samples]
        color = color_map(index % 10)

        # Оси: X = x, Y = time, Z = y.
        axes.plot(
            x_values,
            times,
            y_values,
            color=color,
            linewidth=1.8,
            label=object_name,
        )
        axes.scatter(
            [x_values[0]], [times[0]], [y_values[0]],
            color=color, marker="o", s=35,
        )
        axes.scatter(
            [x_values[-1]], [times[-1]], [y_values[-1]],
            color=color, marker="X", s=55,
        )

    default_title = "Траектория x-t-y"
    if method_name:
        default_title += f" — {method_name}"

    axes.set_title(title or default_title, pad=18)
    axes.set_xlabel("x")
    axes.set_ylabel("t, с")
    axes.set_zlabel("y")
    axes.view_init(elev=elevation, azim=azimuth)
    axes.set_box_aspect((1.0, 1.0, 1.0))
    axes.grid(True, alpha=0.3)
    axes.legend(title="Объект")
    figure.suptitle(source_path.name, fontsize=9, color="dimgray", y=0.02)

    if save_path:
        save_path = save_path.expanduser().resolve()
        save_path.parent.mkdir(parents=True, exist_ok=True)
        figure.savefig(save_path, dpi=200, bbox_inches="tight")
        print(f"График траектории сохранён: {save_path}")

    if show:
        ax_xt = figure.add_axes([0.15, 0.04, 0.15, 0.05])
        ax_xy = figure.add_axes([0.33, 0.04, 0.15, 0.05])
        ax_ty = figure.add_axes([0.51, 0.04, 0.15, 0.05])
        ax_reset = figure.add_axes([0.69, 0.04, 0.16, 0.05])

        btn_xt = Button(ax_xt, "Проекция X-T")
        btn_xy = Button(ax_xy, "Проекция X-Y")
        btn_ty = Button(ax_ty, "Проекция T-Y")
        btn_reset = Button(ax_reset, "Сброс камеры")

        def set_view_xt(event):
            axes.view_init(elev=90.0, azim=0.0)
            figure.canvas.draw_idle()

        def set_view_xy(event):
            axes.view_init(elev=0.0, azim=-90.0)
            figure.canvas.draw_idle()

        def set_view_ty(event):
            axes.view_init(elev=0.0, azim=0.0)
            figure.canvas.draw_idle()

        def set_view_reset(event):
            axes.view_init(elev=DEFAULT_ELEVATION, azim=DEFAULT_AZIMUTH)
            figure.canvas.draw_idle()

        btn_xt.on_clicked(set_view_xt)
        btn_xy.on_clicked(set_view_xy)
        btn_ty.on_clicked(set_view_ty)
        btn_reset.on_clicked(set_view_reset)

        def on_close(event):
            try:
                save_camera_settings(axes.elev, axes.azim)
            except Exception:
                pass

        figure.canvas.mpl_connect("close_event", on_close)
        plt.show()
    else:
        plt.close(figure)


def plot_energy_analysis(
    analysis: EnergyAnalysis,
    method_name: str | None,
    source_path: Path,
    save_path: Path | None,
    show: bool,
) -> None:
    try:
        import matplotlib.pyplot as plt
    except ModuleNotFoundError as error:
        raise RuntimeError(
            "Не установлена библиотека matplotlib. Выполните: "
            "python -m pip install -r Tools/requirements.txt"
        ) from error

    times = [sample.time for sample in analysis.samples]
    figure, (energy_axes, delta_axes) = plt.subplots(
        2, 1, figsize=(11, 8), sharex=True, gridspec_kw={"height_ratios": [2, 1.4]}
    )
    figure.subplots_adjust(hspace=0.25)

    energy_axes.plot(
        times,
        analysis.actual_energy,
        label="Фактическая механическая энергия",
        linewidth=1.8,
    )

    if analysis.correction_valid and analysis.corrected_energy is not None:
        energy_axes.plot(
            times,
            analysis.corrected_energy,
            label="Без прямого вклада верёвочного решателя",
            linewidth=1.8,
            linestyle="--",
        )
        delta_axes.plot(
            times,
            analysis.cumulative_integrator,
            label="Интегратор",
            linewidth=1.5,
        )
        delta_axes.plot(
            times,
            analysis.cumulative_collision,
            label="Столкновения",
            linewidth=1.5,
        )
        delta_axes.plot(
            times,
            analysis.cumulative_rope_position,
            label="Позиционная коррекция верёвки",
            linewidth=1.5,
        )
        delta_axes.plot(
            times,
            analysis.cumulative_rope_velocity,
            label="Скоростная коррекция верёвки",
            linewidth=1.5,
        )
        delta_axes.axhline(0.0, linewidth=0.8, alpha=0.6)
        delta_axes.set_ylabel("Накопленный вклад")
        delta_axes.set_title("Накопленные изменения энергии по этапам")
        delta_axes.legend(loc="best", fontsize=8)
    else:
        delta_axes.axis("off")
        delta_axes.text(
            0.02,
            0.85,
            "Поправка не рассчитана: " + (analysis.warning or "недостаточно данных"),
            transform=delta_axes.transAxes,
            va="top",
            wrap=True,
        )

    energy_axes.set_ylabel("Механическая энергия")
    energy_axes.set_title("Фактическая и скорректированная энергия")
    energy_axes.grid(True, alpha=0.3)
    energy_axes.legend(loc="best")
    delta_axes.set_xlabel("Время, с")
    delta_axes.grid(True, alpha=0.3)

    title = "Энергетический анализ"
    if method_name:
        title += f" — {method_name}"
    figure.suptitle(f"{title}\n{source_path.name}", fontsize=11)
    figure.tight_layout(rect=(0, 0, 1, 0.94))

    if save_path:
        save_path = save_path.expanduser().resolve()
        save_path.parent.mkdir(parents=True, exist_ok=True)
        figure.savefig(save_path, dpi=200, bbox_inches="tight")
        print(f"График энергетического анализа сохранён: {save_path}")

    if show:
        plt.show()
    else:
        plt.close(figure)


def main() -> int:
    arguments = parse_arguments()

    if arguments.energy_only and arguments.no_energy_analysis:
        print("Ошибка: --energy-only нельзя использовать вместе с --no-energy-analysis.", file=sys.stderr)
        return 2

    if arguments.no_show and not (
        arguments.save or arguments.save_energy or arguments.list_objects
    ):
        print(
            "Ошибка: --no-show следует использовать вместе с --save, "
            "--save-energy или --list-objects.",
            file=sys.stderr,
        )
        return 2

    try:
        csv_path = (
            arguments.csv_file or choose_csv_file(arguments.initial_directory)
        ).expanduser().resolve()
        data = read_trajectory(csv_path)

        if arguments.list_objects:
            for object_name, samples in data.trajectories.items():
                print(f"{object_name}: {len(samples)} точек")
            if data.energy_samples is not None:
                print(f"Энергетическая диагностика: {len(data.energy_samples)} уникальных временных выборок")
            elif data.energy_unavailable_reason:
                print(f"Энергетическая диагностика недоступна: {data.energy_unavailable_reason}")
            return 0

        show = not arguments.no_show

        if not arguments.energy_only:
            trajectories = select_trajectories(data, arguments.objects)
            plot_trajectories(
                trajectories=trajectories,
                method_name=data.method_name,
                source_path=csv_path,
                title=arguments.title,
                save_path=arguments.save,
                show=show,
                elevation=arguments.elevation,
                azimuth=arguments.azimuth,
            )

        if not arguments.no_energy_analysis:
            analysis = build_energy_analysis(data)
            if analysis is None:
                reason = data.energy_unavailable_reason or "в CSV отсутствуют энергетические данные"
                print(f"\nЭнергетический анализ пропущен: {reason}")
                if arguments.energy_only:
                    return 1
            else:
                print_energy_summary(analysis)
                plot_energy_analysis(
                    analysis=analysis,
                    method_name=data.method_name,
                    source_path=csv_path,
                    save_path=arguments.save_energy,
                    show=show,
                )

        return 0
    except (FileNotFoundError, OSError, RuntimeError, ValueError) as error:
        print(f"Ошибка: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
