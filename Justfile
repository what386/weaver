set positional-arguments

default:
    just --list

restore:
    dotnet restore Weaver.slnx --locked-mode

build: restore
    dotnet build Weaver.slnx --no-restore

test: restore
    dotnet test Weaver.slnx --no-restore

fmt: restore
    dotnet format Weaver.slnx --no-restore

lint: restore
    dotnet format Weaver.slnx --verify-no-changes --no-restore
    dotnet build Weaver.slnx --configuration Release --no-restore -p:TreatWarningsAsErrors=true

verify-release: lint
    dotnet test Weaver.slnx --configuration Release --no-build --no-restore

run *args:
    dotnet run --project src/Weaver/Weaver.csproj -- "$@"

publish +runtimes:
    bash scripts/build.sh "$@"

package +runtimes:
    bash scripts/package.sh "$@"
