# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# The ODF Validator of the ODF Toolkit (The Document Foundation) for the nightly validation of ODP, OTP and FODP files (T36.25.02, FR-TST-196): the released program from Maven Central, pinned by its
# hash, on the OpenJDK image of Microsoft, pinned by its digest. version.txt has the version. The program is under the Apache License 2.0 and is not part of this repository.
#
#   docker build -t powersharp-odfvalidator eng/containers/odfvalidator
#   docker run --rm --network none -v "$PWD":/data:ro powersharp-odfvalidator 1.3 /data/deck.odp /data/deck.fodp
FROM mcr.microsoft.com/openjdk/jdk@sha256:10e859984de12d904fff8a6885f0923dcdae4c42417b863ee93daa68f076340a
ADD --checksum=sha256:5684feec5cbdcd5783998978c096ac9ccea53a454e2d6ae803ce482d2336d1dc https://repo1.maven.org/maven2/org/odftoolkit/odfvalidator/0.13.0/odfvalidator-0.13.0-jar-with-dependencies.jar /opt/odfvalidator.jar
RUN chmod 644 /opt/odfvalidator.jar
COPY odfvalidator /usr/local/bin/odfvalidator
ENTRYPOINT ["bash", "/usr/local/bin/odfvalidator"]
