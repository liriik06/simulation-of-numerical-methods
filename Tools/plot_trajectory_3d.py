#!/usr/bin/env python3
"""Build a three-dimensional x-y-time trajectory plot from a simulation CSV."""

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

CONFIG_FILE_NAME = "camera_config.json"
DEFAULT_ELEVATION = 24.0
DEFAULT_AZIMUTH = -58.0


@dataclass(frozen=True)
class Sample:
    time: float
    x: float
    y: float


@dataclass(frozen=True)
class TrajectoryData:
    trajectories: dict[str, list[Sample]]
    method_name: str | None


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
        description="Построить 3D-траекторию с осями x, t и y из CSV симуляции."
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
    parser.add_argument("--title", help="Пользовательский заголовок графика.")
    parser.add_argument(
        "--save",
        type=Path,
        help="Сохранить график в PNG, SVG или PDF по указанному пути.",
    )
    parser.add_argument(
        "--no-show",
        action="store_true",
        help="Не открывать интерактивное окно. Обычно используется вместе с --save.",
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


def parse_number(value: str, column: str, line_number: int) -> float:
    text = value.strip().replace("\u00a0", "").replace(" ", "")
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

    trajectories: defaultdict[str, list[Sample]] = defaultdict(list)
    methods: set[str] = set()

    for row_offset, row in enumerate(reader, start=1):
        line_number = header_index + row_offset + 1
        if not row or all(not (value or "").strip() for value in row.values()):
            continue

        object_name = (
            (row.get(object_column, "") if object_column else "").strip()
            or "trajectory"
        )
        sample = Sample(
            time=parse_number(row.get(time_column, ""), time_column, line_number),
            x=parse_number(row.get(x_column, ""), x_column, line_number),
            y=parse_number(row.get(y_column, ""), y_column, line_number),
        )
        trajectories[object_name].append(sample)

        if method_column:
            method = row.get(method_column, "").strip()
            if method:
                methods.add(method)

    if not trajectories:
        raise ValueError("В CSV нет строк с траекторией.")

    for samples in trajectories.values():
        samples.sort(key=lambda sample: sample.time)

    method_name = ", ".join(sorted(methods)) if methods else None
    return TrajectoryData(dict(trajectories), method_name)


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

    # Увеличиваем нижний отступ окна для размещения кнопок проекций
    figure = plt.figure(figsize=(10, 8.5))
    axes = figure.add_subplot(111, projection="3d")
    figure.subplots_adjust(bottom=0.15)
    color_map = plt.get_cmap("tab10")

    for index, (object_name, samples) in enumerate(trajectories.items()):
        times = [sample.time for sample in samples]
        x_values = [sample.x for sample in samples]
        y_values = [sample.y for sample in samples]
        color = color_map(index % 10)

        # Оси: X = x, Y = time, Z = y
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
        print(f"График сохранён: {save_path}")

    if show:
        # Создаем интерактивные кнопки для переключения проекций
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

        # Сохранение параметров камеры в конфиг при закрытии окна
        def on_close(event):
            try:
                save_camera_settings(axes.elev, axes.azim)
            except Exception:
                pass

        figure.canvas.mpl_connect("close_event", on_close)
        plt.show()
    else:
        plt.close(figure)


def main() -> int:
    arguments = parse_arguments()

    if arguments.no_show and arguments.save is None and not arguments.list_objects:
        print("Ошибка: --no-show следует использовать вместе с --save.", file=sys.stderr)
        return 2

    try:
        csv_path = (
            arguments.csv_file
            or choose_csv_file(arguments.initial_directory)
        ).expanduser().resolve()
        data = read_trajectory(csv_path)

        if arguments.list_objects:
            for object_name, samples in data.trajectories.items():
                print(f"{object_name}: {len(samples)} точек")
            return 0

        trajectories = select_trajectories(data, arguments.objects)
        plot_trajectories(
            trajectories=trajectories,
            method_name=data.method_name,
            source_path=csv_path,
            title=arguments.title,
            save_path=arguments.save,
            show=not arguments.no_show,
            elevation=arguments.elevation,
            azimuth=arguments.azimuth,
        )
        return 0
    except (FileNotFoundError, OSError, RuntimeError, ValueError) as error:
        print(f"Ошибка: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
