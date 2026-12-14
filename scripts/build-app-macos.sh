#!/usr/bin/env bash
# Etapa 4 do porte: gera "GP200 Custom Editor.app" (macOS arm64) e um .zip em artifacts/.
# Uso: ./scripts/build-app-macos.sh
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/Editor.Avalonia/Gp200.Replica.Avalonia.csproj"
name="GP200 Custom Editor"
bundle_id="com.goaltoday.gp200customeditor"
stage="$root/artifacts/macos-build"
publish="$stage/publish"
app="$stage/$name.app"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1

# Versão lida do csproj (InformationalVersion), ex.: R2.Stock-Custom.CleanMenus.20261030-avalonia
version="$(sed -n 's:.*<InformationalVersion>\(.*\)</InformationalVersion>.*:\1:p' "$project" | head -1)"
short_version="$(date +%Y.%m.%d)"

echo "==> 1/5 Compilando componentes nativos"
"$root/scripts/build-native-macos.sh"

echo "==> 2/5 dotnet publish (osx-arm64, autossuficiente)"
rm -rf "$stage"; mkdir -p "$stage"
dotnet restore "$project" -r osx-arm64 --configfile "$root/NuGet.Config" --source https://api.nuget.org/v3/index.json -v quiet
dotnet publish "$project" --no-restore -c Release -r osx-arm64 --self-contained true -o "$publish" -v quiet -nologo

echo "==> 3/5 Montando $name.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
# Data e Converter ficam ao lado do executável: AppPaths/código usam AppContext.BaseDirectory = Contents/MacOS.
cp -R "$publish/." "$app/Contents/MacOS/"
rm -f "$app/Contents/MacOS/"*.pdb
chmod +x "$app/Contents/MacOS/GP200 Replica" "$app/Contents/MacOS/Converter/GP200ConversionWorker"

iconset="$stage/AppIcon.iconset"; mkdir -p "$iconset"
swift "$root/scripts/make-icon-macos.swift" "$stage/icon1024.png"
for sz in 16 32 128 256 512; do
  sips -z $sz $sz "$stage/icon1024.png" --out "$iconset/icon_${sz}x${sz}.png" >/dev/null
  sips -z $((sz*2)) $((sz*2)) "$stage/icon1024.png" --out "$iconset/icon_${sz}x${sz}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/AppIcon.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>$name</string>
  <key>CFBundleDisplayName</key><string>$name</string>
  <key>CFBundleIdentifier</key><string>$bundle_id</string>
  <key>CFBundleExecutable</key><string>GP200 Replica</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$short_version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.music</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSHumanReadableCopyright</key><string>Copyright (C) 2026 Goaltoday. GPL-3.0-only.</string>
  <key>CFBundleDocumentTypes</key>
  <array><dict>
    <key>CFBundleTypeName</key><string>GP-200 Preset</string>
    <key>CFBundleTypeExtensions</key><array><string>prst</string></array>
    <key>CFBundleTypeRole</key><string>Editor</string>
  </dict></array>
</dict>
</plist>
PLIST

echo "==> 4/5 Assinatura ad-hoc"
codesign --force --deep -s - "$app"
codesign --verify --deep --strict "$app"

echo "==> 5/5 Copiando para artifacts/"
rm -rf "$root/artifacts/$name.app" "$root/artifacts/$name.zip"
cp -R "$app" "$root/artifacts/"
(cd "$root/artifacts" && ditto -c -k --keepParent "$name.app" "$name.zip")
echo "Pronto: $root/artifacts/$name.app e $root/artifacts/$name.zip"
