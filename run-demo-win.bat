@echo off
chcp 65001 >nul
cd /d "%~dp0build"
"C:\Program Files\dotnet\dotnet.exe" MetaGraph.Demo.Win.dll
