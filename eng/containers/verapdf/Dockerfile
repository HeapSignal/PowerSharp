# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# veraPDF for the nightly validation of PDF exports (T36.14.01, FR-TST-342, FR-TST-345): the image of the veraPDF project itself, pinned by its digest, which is its checksum. version.txt has the
# version; the reports of veraPDF repeat it, and the logs of the harness record it. Renew both together, and VERAPDF_IMAGE in .github/workflows/nightly.yml; ContainerPinTests compares the three.
#
#   docker build -t powersharp-verapdf eng/containers/verapdf
#   docker run --rm --network none -v "$PWD":/data:ro powersharp-verapdf --format xml --flavour 2b /data/file.pdf
FROM verapdf/cli@sha256:63368707c56282f201d51c04b6697e0f25ba80fae48a855955cecb31512f2d88
