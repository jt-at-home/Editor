#!/usr/bin/env bash
set -euo pipefail

usage() {
    cat <<'EOF'
Usage: packaging/install-linux.sh [--set-default]

Publishes Editor as a self-contained Linux x64 application and installs it
for the current user:
  application  ~/.local/lib/editor (override: EDITOR_INSTALL_DIR)
  launcher    ${XDG_DATA_HOME:-~/.local/share}/applications/editor.desktop
  icon        ${XDG_DATA_HOME:-~/.local/share}/icons/hicolor/scalable/apps/editor.svg

The app is registered as a handler for the MIME types listed in
packaging/mime-types.txt. Existing default applications are only changed when
--set-default is supplied.
EOF
}

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd -- "$script_dir/.." && pwd)"

set_default=false
for argument in "$@"; do
    case "$argument" in
        --set-default)
            set_default=true
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            echo "Unknown option: $argument" >&2
            usage >&2
            exit 2
            ;;
    esac
done

die() {
    echo "Editor install: $*" >&2
    exit 1
}

command -v dotnet >/dev/null 2>&1 || die "the .NET SDK ('dotnet') is required to build the application"
[ -f "$script_dir/mime-types.txt" ] || die "missing $script_dir/mime-types.txt"
[ -f "$script_dir/editor.desktop.in" ] || die "missing $script_dir/editor.desktop.in"
[ -f "$script_dir/icons/editor.svg" ] || die "missing $script_dir/icons/editor.svg"
[ -f "$script_dir/icons/editor.png" ] || die "missing $script_dir/icons/editor.png"

if [ "$set_default" = true ] && ! command -v xdg-mime >/dev/null 2>&1; then
    die "--set-default requires xdg-mime"
fi

install_dir="${EDITOR_INSTALL_DIR:-${HOME}/.local/lib/editor}"
data_home="${XDG_DATA_HOME:-${HOME}/.local/share}"
applications_dir="${data_home}/applications"
desktop_destination="${applications_dir}/editor.desktop"
icons_dir="${data_home}/icons"
icon_destination="${icons_dir}/hicolor/scalable/apps/editor.svg"
icon_png_destination="${icons_dir}/hicolor/256x256/apps/editor.png"

case "$install_dir" in
    ""|"/"|"$HOME"|"$HOME/")
        die "refusing unsafe install directory: '$install_dir'"
        ;;
esac

install_dir="$(realpath -m -- "$install_dir")"
desktop_destination="$(realpath -m -- "$desktop_destination")"
icon_destination="$(realpath -m -- "$icon_destination")"
icon_png_destination="$(realpath -m -- "$icon_png_destination")"

mime_types=()
while IFS= read -r line; do
    line="${line%%#*}"
    line="${line//[[:space:]]/}"
    if [ -n "$line" ]; then
        mime_types+=("$line")
    fi
done < "$script_dir/mime-types.txt"

[ "${#mime_types[@]}" -gt 0 ] || die "the MIME type list is empty"

mime_list=""
for mime_type in "${mime_types[@]}"; do
    mime_list+="${mime_type};"
done

staging="$(mktemp -d "${TMPDIR:-/tmp}/editor-install.XXXXXX")"
cleanup() {
    rm -rf -- "$staging"
}
trap cleanup EXIT

echo "Publishing Editor (self-contained linux-x64)..."
dotnet publish "$repo_root/src/Editor/Editor.csproj" \
    -c Release \
    -r linux-x64 \
    --self-contained true \
    -p:PublishSingleFile=false \
    -p:PublishReadyToRun=true \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -o "$staging/app" \
    --nologo

mkdir -p "$(dirname -- "$install_dir")"
mkdir -p "$applications_dir"
mkdir -p "$(dirname -- "$icon_destination")"
mkdir -p "$(dirname -- "$icon_png_destination")"

# Install the application directory by swapping in a complete new copy.
new_install_dir="${install_dir}.new.$$"
rm -rf -- "$new_install_dir"
cp -a -- "$staging/app" "$new_install_dir"
if [ -e "$install_dir" ]; then
    rm -rf -- "$install_dir"
fi
mv -- "$new_install_dir" "$install_dir"
chmod 755 -- "$install_dir/Editor"

escape_sed_replacement() {
    local value="$1"
    value="${value//\\/\\\\}"
    value="${value//&/\\&}"
    value="${value//|/\\|}"
    printf '%s' "$value"
}

exec_value="\"${install_dir}/Editor\""
exec_escaped="$(escape_sed_replacement "$exec_value")"
mime_escaped="$(escape_sed_replacement "$mime_list")"

sed \
    -e "s|@EXEC@|$exec_escaped|g" \
    -e "s|@MIMETYPES@|$mime_escaped|g" \
    "$script_dir/editor.desktop.in" > "$desktop_destination"
chmod 644 -- "$desktop_destination"
install -m 644 -- "$script_dir/icons/editor.svg" "$icon_destination"
install -m 644 -- "$script_dir/icons/editor.png" "$icon_png_destination"

if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -q -t -f "$icons_dir/hicolor" || true
fi

if command -v desktop-file-validate >/dev/null 2>&1; then
    desktop-file-validate "$desktop_destination"
fi

if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$applications_dir"
else
    echo "Warning: update-desktop-database is not installed; the launcher may need a desktop refresh." >&2
fi

if [ "$set_default" = true ]; then
    failures=0
    for mime_type in "${mime_types[@]}"; do
        if ! xdg-mime default editor.desktop "$mime_type"; then
            echo "Warning: could not set Editor as the default for $mime_type" >&2
            failures=$((failures + 1))
        fi
    done
    if [ "$failures" -gt 0 ]; then
        echo "Editor was installed, but $failures default associations could not be changed." >&2
    else
        echo "Editor is now the default handler for the listed text/source MIME types."
    fi
else
    echo "Editor was registered as an available handler. Existing default applications were not changed."
    echo "Re-run with --set-default to make Editor the default for the listed MIME types."
fi

echo "Installed application: $install_dir"
echo "Desktop entry:         $desktop_destination"
echo "Application icon:      $icon_destination"
echo "Launch Editor from the application menu or choose it in a file's Open With menu."
