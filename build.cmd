@echo off
chcp 65001 >nul
echo ????? .NET 10 SDK?...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o dist
echo.
echo ??: dist\GtaLatencyOsd.exe
pause
