#!/usr/bin/env bash
set -euo pipefail

versao_sdk="$(dotnet --version)"
IFS=. read -r sdk_major sdk_minor sdk_patch <<< "$versao_sdk"
if (( sdk_major != 10 || sdk_minor != 0 || sdk_patch < 405 )); then
  echo "SDK .NET 10.0.405 ou superior é obrigatório. Encontrado: $versao_sdk" >&2
  exit 1
fi

printf 'SDK detectado: %s\n' "$versao_sdk"
dotnet restore Netgatewaysaver.slnx --force-evaluate
projetos_auditados=(
  Netgatewaysaver.csproj
  Netgatewaysaver.Core/Netgatewaysaver.Core.csproj
  Netgatewaysaver.Desktop/Netgatewaysaver.Desktop.csproj
  Netgatewaysaver.Platform.Windows/Netgatewaysaver.Platform.Windows.csproj
  Netgatewaysaver.Platform.Linux/Netgatewaysaver.Platform.Linux.csproj
  Netgatewaysaver.Platform.MacOS/Netgatewaysaver.Platform.MacOS.csproj
)
for projeto in "${projetos_auditados[@]}"; do
  printf '\nAuditoria de dependências: %s\n' "$projeto"
  dotnet list "$projeto" package --vulnerable --include-transitive
done

dotnet build Netgatewaysaver.slnx -c Release --no-restore
dotnet run --project Tests/Core/Netgatewaysaver.Core.Tests.csproj -c Release --no-build
sistema="$(uname -s)"
case "$sistema" in
  MINGW*|MSYS*|CYGWIN*|Windows_NT)
    dotnet run --project Tests/Netgatewaysaver.Tests.csproj -c Release --no-build
    ;;
  *)
    printf 'Testes WPF não executados neste host (%s); executar em Windows.\n' "$sistema"
    ;;
esac
printf 'Validação concluída. Confira e versione os packages.lock.json gerados.\n'
