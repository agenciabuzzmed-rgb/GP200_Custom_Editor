#!/usr/bin/env bash
# Compila os componentes nativos no macOS arm64 (clang) e copia para o Editor.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/artifacts/native-macos"
cmake -S "$root/Native" -B "$out" -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES=arm64
cmake --build "$out" --config Release --parallel 4
cp -f "$out/GP200ConversionWorker" "$root/Editor/Converter/GP200ConversionWorker"
cp -f "$out/libr8brain-gp200.dylib" "$root/Editor/Data/libr8brain-gp200.dylib"
chmod +x "$root/Editor/Converter/GP200ConversionWorker"
echo "Binários do macOS copiados para Editor/Converter e Editor/Data."
