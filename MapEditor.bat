@echo off
rem STARFORGE Mapper: builds the catalog from BlueMoon on first run, then opens the editor.
cd /d "%~dp0"
python -E Tools\mapeditor_setup.py %*
start "" "%~dp0MapEditor\index.html"
