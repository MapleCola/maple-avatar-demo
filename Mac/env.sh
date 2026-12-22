if [ -z "${DOTNET_ROOT:-}" ]; then
    if ! command -v dotnet >/dev/null; then echo "Set DOTNET_ROOT to the arm64 .NET 8 SDK directory." >&2; exit 1; fi
    export DOTNET_ROOT="$(python3 -c 'import os,shutil;print(os.path.dirname(os.path.realpath(shutil.which("dotnet"))))')"
fi
export PATH="$DOTNET_ROOT:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export BUILD="${BUILD:-$PWD/../stage}"
export DOTNET_CLI_HOME="$BUILD/home" NUGET_PACKAGES="$BUILD/packages"
mkdir -p "$BUILD"
