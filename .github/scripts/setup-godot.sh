#!/bin/sh
# Installs Godot's Linux editor at GODOT_VERSION, and its export templates given "templates", each checked against the
# release's checksums, and names the editor in GITHUB_ENV's GODOT: setup-godot.sh [templates]
set -eu

# Godot names the runner's architecture as the kernel does, except Arm's
arch="$(uname -m | sed 's/aarch64/arm64/')"
base="https://github.com/godotengine/godot-builds/releases/download/${GODOT_VERSION}-stable"
name="Godot_v${GODOT_VERSION}-stable_mono_linux"

# A download now and then times out, or fails with a status curl doesn't take for a passing one
download() {
	curl -fsSL --retry 7 --retry-all-errors --connect-timeout 30 -o "${1}" "${base}/${2}"
}

fetch() {
	download "${1}" "${2}"
	[ "$(grep " ${2}\$" SHA512-SUMS.txt | cut -d' ' -f1)" = "$(shasum -a 512 "${1}" | cut -d' ' -f1)" ] ||
		{ echo "Checksum mismatch: ${2}" >&2; exit 1; }
}

download SHA512-SUMS.txt SHA512-SUMS.txt
fetch godot.zip "${name}_${arch}.zip"
unzip -q godot.zip -d "${HOME}/godot"
bin="${HOME}/godot/${name}_${arch}/${name}.${arch}"
chmod +x "${bin}"
echo "GODOT=${bin}" >> "${GITHUB_ENV}"

if [ "${1:-}" = templates ]; then
	fetch templates.tpz "Godot_v${GODOT_VERSION}-stable_mono_export_templates.tpz"
	unzip -q templates.tpz -d "${HOME}/tpl"
	mkdir -p "${HOME}/.local/share/godot/export_templates"
	mv "${HOME}/tpl/templates" "${HOME}/.local/share/godot/export_templates/${GODOT_VERSION}.stable.mono"
fi
