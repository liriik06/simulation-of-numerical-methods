@echo off
setlocal
set "PROJECT_DIR=%~dp0.."
set "VENV_PYTHON=%PROJECT_DIR%\.venv\Scripts\python.exe"

if exist "%VENV_PYTHON%" (
    "%VENV_PYTHON%" "%~dp0plot_trajectory_3d.py" %*
) else (
    python "%~dp0plot_trajectory_3d.py" %*
)
if errorlevel 1 pause
