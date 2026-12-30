#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
#   bash eng/ci/pack-native-smoke.sh <folder of cargo xtask pack>
#   bash eng/ci/pack-native-smoke.sh --managed-only
#
# Packs PowerSharp.Rendering.Native with the libraries of the folder, or without any, and the packages that it depends on. Then builds the smoke app that takes it from
# there (tests/PowerSharp.Rendering.Native.Smoke, T26.17.05). Everything is in artifacts/native-smoke:
#
#   packages/   the packages
#   project/    an app as somebody else has it: its own project, the packages from the folder above, and none of the settings of this repository
#   app/        the app without a runtime identifier, which has the libraries of every platform: dotnet PowerSharp.Rendering.Native.Smoke.dll [--expect-managed]
set -euo pipefail

if [ "${1:?the folder of cargo xtask pack, or --managed-only}" = "--managed-only" ]; then
  assets="-p:AllowManagedOnlyNativePackage=true"
else
  assets="-p:PowerSharpNativeAssets=$(cd "$1" && pwd)"
fi
cd "$(dirname "$0")/../.."
name=PowerSharp.Rendering.Native.Smoke
out="$PWD/artifacts/native-smoke"
rm -rf "$out"
mkdir -p "$out/packages" "$out/project"

for project in PowerSharp.Primitives PowerSharp.Graphics PowerSharp.Packaging PowerSharp.Text PowerSharp.Imaging PowerSharp PowerSharp.Rendering; do
  dotnet pack "src/$project" -c Release -o "$out/packages"
done
dotnet pack src/PowerSharp.Rendering.Native -c Release "$assets" -o "$out/packages"
version="$(basename "$out"/packages/PowerSharp.Rendering.Native.*.nupkg .nupkg)"
version="${version#PowerSharp.Rendering.Native.}"

# Empty files, so that MSBuild does not look for those of the repository above them.
for file in Directory.Build.props Directory.Build.targets Directory.Packages.props; do
  echo '<Project />' > "$out/project/$file"
done
cat > "$out/project/$name.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="../../../tests/$name/Sources.props" />
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <PublishAot>true</PublishAot>
    <InvariantGlobalization>true</InvariantGlobalization>
    <!-- Not the cache of the user, which would keep the first package of a version. -->
    <RestorePackagesPath>obj/packages</RestorePackagesPath>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../../../tests/$name/Program.cs" />
    <PackageReference Include="PowerSharp.Rendering.Native" Version="[$version]" />
  </ItemGroup>
</Project>
PROJECT
cat > "$out/project/nuget.config" <<'CONFIG'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="packed" value="../packages" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="packed">
      <package pattern="PowerSharp" />
      <package pattern="PowerSharp.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
CONFIG
# CI=true would ask for a lock file.
env -u CI dotnet build "$out/project/$name.csproj" -c Release -o "$out/app"
