@echo off
setlocal
pushd "%~dp0"
dotnet restore Netgatewaysaver.slnx --locked-mode -m:1
if errorlevel 1 goto erro
dotnet build Netgatewaysaver.slnx -c Release --no-restore -m:1 -fl "-flp:logfile=compilacao-preview41.txt;verbosity=minimal;encoding=UTF-8"
if errorlevel 1 goto erro
dotnet run --project Netgatewaysaver.csproj -c Release --no-build
if errorlevel 1 goto erro
popd
exit /b 0
:erro
echo Confira as mensagens acima e o arquivo compilacao-preview41.txt caso a compilacao tenha iniciado.
pause
popd
exit /b 1
