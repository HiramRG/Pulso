#!/usr/bin/env bash
# Compila Pulso.exe en Linux (Ubuntu: apt install mono-complete dotnet-sdk-8.0). Con "dev" genera además la versión de pruebas.
set -euo pipefail
cd "$(dirname "$0")"; mkdir -p dist
CSC=$(find /usr/lib/dotnet /usr/share/dotnet -path "*/Roslyn/bincore/csc.dll" 2>/dev/null | sort -V | tail -1 || true)
R=/usr/lib/mono/4.8-api
refs=(); for a in mscorlib System System.Core System.Drawing System.Windows.Forms System.Web.Extensions System.Management Microsoft.CSharp WindowsBase; do refs+=("-r:$R/$a.dll"); done
refs+=("-r:lib/LibreHardwareMonitorLib.dll")
res=(); for f in lib/*.dll; do res+=("-res:$f,lib.$(basename "$f")"); done
out=dist/Pulso.exe; def=""
if [ "${1:-}" = dev ]; then mkdir -p dist/dev; out=dist/dev/Pulso.exe; def="-d:DEV"; fi
icon=(); [ -f assets/pulso.ico ] && icon=(-win32icon:assets/pulso.ico)
dotnet "$CSC" -nologo -noconfig -nostdlib -langversion:latest -deterministic -optimize+ -platform:x64 -target:winexe -warn:4 $def \
  -win32manifest:app.manifest "${icon[@]}" "${refs[@]}" "${res[@]}" -out:$out src/*.cs
ls -l "$out"
