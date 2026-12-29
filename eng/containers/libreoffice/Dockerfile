# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# A headless LibreOffice with the test fonts for the nightly cross-checks (T36.13.01, T35.15.03, FR-TST-340, FR-TST-341, FR-TST-345). The release comes from The Document Foundation and is checked
# against the hash in versions.txt. The build context is the root of the repository, because the font set and its manifest are there:
#
#   docker build -f eng/containers/libreoffice/Dockerfile --build-arg RELEASE=current -t powersharp-libreoffice:current .
#
# eng/containers/libreoffice/soffice runs it like a program that is installed.
FROM debian:trixie-slim@sha256:faa19aad47c2bab02ff384beff2e98af8a452d6a089015a639b502e123d48979

ARG RELEASE=current

RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates curl fontconfig jq python3 \
      libcairo2 libcups2t64 libdbus-1-3 libegl1 libgl1 libglib2.0-0t64 libice6 libnspr4 libnss3 libsm6 libx11-xcb1 libxext6 libxinerama1 libxrandr2 libxrender1 libxslt1.1 \
 && rm -rf /var/lib/apt/lists/*

COPY eng/containers/libreoffice/versions.txt /opt/powersharp/eng/containers/libreoffice/versions.txt
COPY eng/fonts/install-test-fonts.sh /opt/powersharp/eng/fonts/install-test-fonts.sh
COPY corpus/fonts/test-font-set.json /opt/powersharp/corpus/fonts/test-font-set.json
COPY corpus/manifest/public-web.json /opt/powersharp/corpus/manifest/public-web.json

RUN bash /opt/powersharp/eng/fonts/install-test-fonts.sh

RUN set -eu; \
    version="$(awk -v r="$RELEASE" '$1 == r { print $2 }' /opt/powersharp/eng/containers/libreoffice/versions.txt)"; \
    hash="$(awk -v r="$RELEASE" '$1 == r { print $3 }' /opt/powersharp/eng/containers/libreoffice/versions.txt)"; \
    test -n "$version" || { echo "versions.txt has no release $RELEASE" >&2; exit 1; }; \
    cd /tmp; \
    curl -fsSL -o libreoffice.tar.gz "https://download.documentfoundation.org/libreoffice/stable/$version/deb/x86_64/LibreOffice_${version}_Linux_x86-64_deb.tar.gz"; \
    echo "$hash  libreoffice.tar.gz" | sha256sum -c -; \
    tar -xzf libreoffice.tar.gz; \
    dpkg -i LibreOffice_*_deb/DEBS/*.deb; \
    rm -rf libreoffice.tar.gz LibreOffice_*_deb; \
    ln -s /opt/libreoffice*/program/soffice /usr/local/bin/soffice

ENV HOME=/tmp
ENTRYPOINT ["soffice"]
