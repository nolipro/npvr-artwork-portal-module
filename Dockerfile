# syntax=docker/dockerfile:1
#
# NextPVR Artwork Portal module image.
# Derives from the official NextPVR image (linux/amd64), adds the module assembly,
# patches NextPVRServer.deps.json so the ASP.NET Core host can resolve it, and
# enables the hosting startup.
#
# Build:  docker build -t nextpvr-artwork-portal:2.5.12 .
# Run:    see compose.yaml / README.md

ARG NEXTPVR_IMAGE=nextpvr/nextpvr_amd64:stable
ARG DOTNET_SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0

# Stage used only to read /app/NextPVRServer.deps.json (no command runs in it).
FROM ${NEXTPVR_IMAGE} AS nextpvr

FROM ${DOTNET_SDK_IMAGE} AS build
WORKDIR /src

COPY Directory.Build.props ./

COPY src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj src/NextPVR.ArtworkPortal/
COPY tools/PortalInstaller/PortalInstaller.csproj tools/PortalInstaller/
RUN dotnet restore src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj \
 && dotnet restore tools/PortalInstaller/PortalInstaller.csproj

COPY src/NextPVR.ArtworkPortal/ src/NextPVR.ArtworkPortal/
COPY tools/PortalInstaller/ tools/PortalInstaller/

RUN dotnet publish src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj \
      -c Release -o /out/module --no-restore --nologo \
 && dotnet publish tools/PortalInstaller/PortalInstaller.csproj \
      -c Release -o /out/installer --no-restore --nologo

COPY --from=nextpvr /app/NextPVRServer.deps.json /out/deps/NextPVRServer.deps.json
RUN VERSION="$(dotnet msbuild \
      src/NextPVR.ArtworkPortal/NextPVR.ArtworkPortal.csproj \
      -getProperty:Version)" \
    && test -n "$VERSION" \
    && dotnet /out/installer/PortalInstaller.dll patch-deps \
      --deps /out/deps/NextPVRServer.deps.json --version "$VERSION"

FROM ${NEXTPVR_IMAGE}

# Dépendances Perl pour Gracenote et la validation XMLTV.
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
       libxml-parser-perl \
       libhttp-date-perl \
       libjson-perl \
       libjson-xs-perl \
       libwww-perl \
       libhttp-cookies-perl \
       liburi-perl \
    && rm -rf /var/lib/apt/lists/*

# Scripts Gracenote validés.
COPY scripts/epg/ /opt/gracenote/

RUN perl -c /opt/gracenote/zap2xml_hybrid.pl \
    && perl -c /opt/gracenote/validate_xmltv.pl \
    && perl -c /opt/gracenote/epg_postprocess_v2.pl \
    && bash -n /opt/gracenote/zap2xml_hybrid.sh

COPY --from=build /out/module/NextPVR.ArtworkPortal.dll /app/NextPVR.ArtworkPortal.dll
COPY --from=build /out/deps/NextPVRServer.deps.json /app/NextPVRServer.deps.json

# Loads NextPVR.ArtworkPortal.dll inside NextPVR's own ASP.NET Core process.
ENV ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal
