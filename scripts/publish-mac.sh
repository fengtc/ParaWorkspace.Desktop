#!/bin/bash
set -euo pipefail

if [[ "$(uname -s)" != Darwin ]]; then
  echo "请在安装了完整 Xcode 和 .NET MAUI Mac Catalyst 工作负载的 Mac 上运行。" >&2
  exit 1
fi
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
xcrun --sdk macosx --show-sdk-path >/dev/null
xcodebuild -version
dotnet --version
case "$(uname -m)" in
  arm64) rid=maccatalyst-arm64; arch=arm64 ;;
  x86_64) rid=maccatalyst-x64; arch=x86_64 ;;
  *) echo "无法识别 Mac 架构。" >&2; exit 1 ;;
esac

project=src/ParaWorkspace.Desktop.Maui
dotnet publish "$project/ParaWorkspace.Desktop.Maui.csproj" -c Release \
  -f net10.0-maccatalyst -r "$rid" -p:CreatePackage=false "$@"
app="$project/bin/Release/net10.0-maccatalyst/$rid/ParaWorkspace.Desktop.Maui.app"
plist="$app/Contents/Info.plist"
plutil -lint "$plist"
executable="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$plist")"
binary="$app/Contents/MacOS/$executable"
test -x "$binary"
lipo "$binary" -verify_arch "$arch"
if ! codesign --verify --deep --strict "$app"; then
  if codesign -d "$app" 2>/dev/null; then
    echo "应用签名校验失败，请检查签名配置。" >&2
    exit 1
  fi
  codesign --force --deep --sign - "$app"
  codesign --verify --deep --strict "$app"
fi
out="$root/artifacts/macOS/$rid"
mkdir -p "$out"
archive="$out/ParaWorkspace-Desktop.zip"
ditto -c -k --sequesterRsrc --keepParent "$app" "$archive"
printf '应用  %s\n压缩包  %s\n' "$root/$app" "$archive"
