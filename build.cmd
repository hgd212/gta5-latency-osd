REM GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
REM Copyright (c) 2026 hgd212 - https://github.com/hgd212/gta5-latency-osd
REM 许可：PolyForm Noncommercial 1.0.0，禁止商业用途；可搬运，须注明来源。
REM 联系：xgnxhjg38@gmail.com
@echo off
chcp 65001 >nul
echo ????? .NET 10 SDK?...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o dist
echo.
echo ??: dist\GtaLatencyOsd.exe
pause
