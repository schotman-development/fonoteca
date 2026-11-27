#!/usr/bin/env bash
# Puts poppler's pdftoppm and pdfinfo (booklet pages, getBookletPage) under
# ~/.local/opt without root or apt's installer: the Ubuntu .debs are downloaded
# as a user and unpacked with dpkg -x. Libraries beyond libc and libstdc++ come
# along; bin/ holds wrappers that point LD_LIBRARY_PATH at them. See docs/toolchain.md.
set -euo pipefail

version="${POPPLER_VERSION:-26.01.0}"
prefix="${POPPLER_PREFIX:-$HOME/.local/opt}"
target="$prefix/poppler-$version"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

packages=(
  poppler-utils libpoppler156 libcairo2 libfreetype6 liblcms2-2 libjpeg8 libjpeg-turbo8
  libtiff6 libgpgmepp7 libgpg-error0 libassuan9 libwebp7 libjbig0 libdeflate0 liblerc4
  libsharpyuv0 libzstd1 libopenjp2-7 libnss3 libnspr4 libpng16-16t64 libfontconfig1
  libpixman-1-0 libxcb-shm0 libxcb-render0 libxcb1 libxrender1 libxext6 libx11-6
  libglib2.0-0t64 libharfbuzz0b libbrotli1 libxau6 libxdmcp6 libbsd0 libmd0 libpcre2-8-0
)

cd "$work"
for package in "${packages[@]}"; do
  apt-get download "$package" >/dev/null 2>&1 || echo "skipped $package (not in this release)" >&2
done

mkdir -p "$target/root" "$target/bin"
for deb in ./*.deb; do dpkg -x "$deb" "$target/root"; done

for tool in pdftoppm pdfinfo; do
  cat >"$target/bin/$tool" <<WRAP
#!/bin/sh
HERE="\$(dirname "\$(readlink -f "\$0")")/.."
LD_LIBRARY_PATH="\$HERE/root/usr/lib/x86_64-linux-gnu\${LD_LIBRARY_PATH:+:\$LD_LIBRARY_PATH}" exec "\$HERE/root/usr/bin/$tool" "\$@"
WRAP
  chmod +x "$target/bin/$tool"
done

ln -sfn "poppler-$version" "$prefix/poppler"
"$prefix/poppler/bin/pdfinfo" -v 2>&1 | head -1
echo "Put $prefix/poppler/bin on PATH (env.sh)."
