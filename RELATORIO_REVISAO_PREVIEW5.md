# Relatório de revisão — Netgatewaysaver 4.1.0-preview.5

Data: 22/12/2026  
Base: `Netgatewaysaver - Copia(5).rar` enviado nesta conversa.

## Correções aplicadas

1. **Erro CS1061 em `ConexaoLocalExibida.EstadoDoAdaptador`**  
   `Models/FerramentasDeRede.cs` define o membro como `State`. As duas ordenações em `Plataformas/Windows/PortasLocaisWindows.cs` foram corrigidas para usar `r.State`. Não foi criada uma propriedade duplicada apenas para contornar o erro.

2. **Retorno das chamadas de dimensionamento da IP Helper API**  
   `GetExtendedTcpTable` e `GetExtendedUdpTable` agora têm o código de retorno da primeira chamada verificado. O código 122 (`ERROR_INSUFFICIENT_BUFFER`) é tratado como resultado esperado quando a chamada informa o tamanho necessário do buffer; outros erros interrompem a leitura correspondente.

3. **Cultura invariável**  
   As conversões de frequência/banda no leitor Wi-Fi e a conversão numérica do estado TCP usam `CultureInfo.InvariantCulture`, evitando depender da cultura regional da máquina.

## Itens que foram mantidos como avisos/sugestões

- A sugestão de migrar `DllImport` para `LibraryImport` não foi aplicada nesta revisão. É uma recomendação de interoperabilidade/analisador, não o erro CS1061 informado. A migração deve ser feita e validada com build Windows, inclusive conferindo a geração de marshalling dos parâmetros.
- Sugestões de `var`, chaves, formatação, simplificação de `if` e estilo não foram tratadas como erros de compilação.

## Verificações realizadas

- Arquivo RAR5 extraído e fontes revisadas.
- XML dos projetos e `Directory.Build.props`/`NuGet.Config` parseados com sucesso.
- Os seis caminhos de projeto declarados em `Netgatewaysaver.slnx` existem.
- Busca estática confirmou que não restaram referências a `ConexaoLocalExibida.EstadoDoAdaptador`.
- Os projetos de produção foram alinhados à versão `4.1.0-preview.5`.

## Limitação importante

O ambiente desta revisão não possui `dotnet`, MSBuild ou compilador C#. Portanto, **não foi possível executar restore, build, testes automatizados ou NuGet Audit**. Não afirmar que o projeto compila até executar os comandos abaixo no Windows com o .NET SDK exigido:

```powershell
dotnet --info
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet build .\Netgatewaysaver.slnx -c Release --no-restore
dotnet run --project .\Tests\Core\Netgatewaysaver.Core.Tests.csproj -c Release
dotnet run --project .\Tests\Netgatewaysaver.Tests.csproj -c Release
dotnet list .\Netgatewaysaver.slnx package --vulnerable --include-transitive
```

Se o build apontar novos erros, enviar a saída completa do build, não apenas os avisos da Lista de Erros.
