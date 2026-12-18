#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd -- "$script_dir/.." && pwd)"

die() {
    echo "AppImage build: $*" >&2
    exit 1
}

command -v dotnet >/dev/null 2>&1 || die "the .NET SDK ('dotnet') is required"
command -v curl >/dev/null 2>&1 || die "'curl' is required to download appimagetool"
command -v zsyncmake >/dev/null 2>&1 || die "'zsyncmake' is required (install the 'zsync' package)"
[ -f "$repo_root/src/Editor/Editor.csproj" ] || die "missing Editor project"
[ -f "$script_dir/editor.desktop.in" ] || die "missing editor.desktop.in"
[ -f "$script_dir/mime-types.txt" ] || die "missing mime-types.txt"
[ -f "$script_dir/icons/editor.png" ] || die "missing icons/editor.png"

version="${EDITOR_VERSION:-}"
if [ -z "$version" ]; then
    version="$(git -C "$repo_root" describe --tags --always 2>/dev/null || true)"
fi
[ -n "$version" ] || version="0.0.0"
version="${version#v}"

appimage_tool_version="1.9.1"
appimage_tool_sha256="ed4ce84f0d9caff66f50bcca6ff6f35aae54ce8135408b3fa33abfc3cb384eb0"
tools_dir="$repo_root/artifacts/.tools"
appimage_tool="${EDITOR_APPIMAGETOOL:-$tools_dir/appimagetool-${appimage_tool_version}-x86_64.AppImage}"

if [ -z "${EDITOR_APPIMAGETOOL:-}" ]; then
    mkdir -p "$tools_dir"
    if ! echo "$appimage_tool_sha256  $appimage_tool" | sha256sum -c - >/dev/null 2>&1; then
        curl -fL --retry 3 \
            "https://github.com/AppImage/appimagetool/releases/download/${appimage_tool_version}/appimagetool-x86_64.AppImage" \
            -o "$appimage_tool"
        echo "$appimage_tool_sha256  $appimage_tool" | sha256sum -c -
    fi
    chmod 755 "$appimage_tool"
fi

[ -x "$appimage_tool" ] || die "appimagetool is not executable: $appimage_tool"

output_dir="$repo_root/artifacts"
mkdir -p "$output_dir"
output="$output_dir/Editor-${version}-x86_64.AppImage"
update_info="${EDITOR_UPDATE_INFO:-gh-releases-zsync|jt-at-home|Editor|latest|Editor-*-x86_64.AppImage.zsync}"

work_dir="$(mktemp -d "${TMPDIR:-/tmp}/editor-appimage.XXXXXX")"
cleanup() {
    rm -rf -- "$work_dir"
}
trap cleanup EXIT

appdir="$work_dir/Editor.AppDir"
mkdir -p \
    "$appdir/usr/bin" \
    "$appdir/usr/share/applications" \
    "$appdir/usr/share/doc/editor" \
    "$appdir/usr/share/icons/hicolor/256x256/apps"

echo "Publishing Editor for the AppImage..."
dotnet publish "$repo_root/src/Editor/Editor.csproj" \
    -c Release \
    -r linux-x64 \
    --self-contained true \
    -p:PublishSingleFile=false \
    -p:PublishReadyToRun=true \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -o "$appdir/usr/bin" \
    --nologo

cat > "$appdir/AppRun" <<'EOF'
#!/bin/sh
HERE="$(cd -- "$(dirname -- "$0")" && pwd)"
export LD_LIBRARY_PATH="$HERE/usr/bin${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
exec "$HERE/usr/bin/Editor" "$@"
EOF
chmod 755 "$appdir/AppRun"

mime_list=""
while IFS= read -r line; do
    line="${line%%#*}"
    line="${line//[[:space:]]/}"
    if [ -n "$line" ]; then
        mime_list+="${line};"
    fi
done < "$script_dir/mime-types.txt"

sed \
    -e 's|@EXEC@|Editor|g' \
    -e "s|@MIMETYPES@|$mime_list|g" \
    "$script_dir/editor.desktop.in" > "$appdir/editor.desktop"
printf '\nX-AppImage-Version=%s\n' "$version" >> "$appdir/editor.desktop"
cp "$appdir/editor.desktop" "$appdir/usr/share/applications/editor.desktop"
cp "$script_dir/icons/editor.png" "$appdir/editor.png"
cp "$script_dir/icons/editor.png" "$appdir/usr/share/icons/hicolor/256x256/apps/editor.png"
ln -s editor.png "$appdir/.DirIcon"
cp "$repo_root/LICENSE" "$appdir/usr/share/doc/editor/LICENSE"

echo "Building $output..."
(
    cd -- "$output_dir"
    APPIMAGE_EXTRACT_AND_RUN=1 ARCH=x86_64 "$appimage_tool" \
        --no-appstream \
        --updateinformation "$update_info" \
        "$appdir" "$output"
)

zsync_file="$output.zsync"
[ -f "$zsync_file" ] || die "appimagetool did not create $zsync_file"

echo "Built: $output"
echo "Update file: $zsync_file"
sha256sum "$output" "$zsync_file"
