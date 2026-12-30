#!/usr/bin/env bash
# Installs the two reference tools that check the web exports (T30.27.01, T30.27.03, TR-WEB-003, TR-WEB-008): the Nu Html Checker of the W3C and cmark-gfm of GitHub, each pinned by its hash.
#
#   bash eng/ci/install-web-validators.sh <folder>
#
# writes the commands <folder>/vnu, which needs java on PATH, and <folder>/cmark-gfm, which is built here and needs cmake and a C compiler. POWERSHARP_VNU and POWERSHARP_CMARK name them for the tests.
# Written for bash 3.2, which macOS has.
set -euo pipefail
if [ $# -ne 1 ]; then
  echo "usage: install-web-validators.sh <folder>" >&2
  exit 2
fi

# The releases of the checker have dates as versions; its maintainers publish them in the npm registry. Nothing of npm runs here.
vnu_version=26.12.22
vnu_sha256=1350f94d396a5efef624a887a7292737e37eb9b68fcdb4e09fcd32eec4ee984f
cmark_version=0.29.0.gfm.14
cmark_sha256=1c1acf50c5e9939e170b6e017ec06fcf94abeb383670b819d091a285b7ba11fe

mkdir -p "$1"
folder="$(cd "$1" && pwd)"

fetch() {
  curl -fsSL --retry 5 --retry-all-errors --proto '=https' -o "$2" "$1"
  if command -v sha256sum > /dev/null; then
    echo "$3  $2" | sha256sum -c -
  else
    echo "$3  $2" | shasum -a 256 -c -
  fi
}

fetch "https://registry.npmjs.org/vnu-jar/-/vnu-jar-$vnu_version.tgz" "$folder/vnu.tgz" "$vnu_sha256"
tar -xzf "$folder/vnu.tgz" -C "$folder" package/build/dist/vnu.jar
cat > "$folder/vnu" <<'SCRIPT'
#!/usr/bin/env bash
exec java -jar "$(dirname "$0")/package/build/dist/vnu.jar" "$@"
SCRIPT
chmod +x "$folder/vnu"

fetch "https://github.com/github/cmark-gfm/archive/refs/tags/$cmark_version.tar.gz" "$folder/cmark-gfm.tar.gz" "$cmark_sha256"
tar -xzf "$folder/cmark-gfm.tar.gz" -C "$folder"
cmake -S "$folder/cmark-gfm-$cmark_version" -B "$folder/cmark-build" -DCMAKE_BUILD_TYPE=Release -DCMARK_TESTS=OFF -DCMARK_SHARED=OFF > "$folder/cmark-build.log"
cmake --build "$folder/cmark-build" >> "$folder/cmark-build.log"
cp "$folder/cmark-build/src/cmark-gfm" "$folder/cmark-gfm"

"$folder/vnu" --version
"$folder/cmark-gfm" --version | head -n 1
