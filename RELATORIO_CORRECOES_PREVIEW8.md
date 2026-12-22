# Relatório de correções — 4.1.0-preview.8

## Escopo
Correção dos erros de compilação reportados após a preview.7, causados por chamadas a membros que não existem nas classes reais.

## Correções aplicadas

| Origem | Chamada incorreta | API existente utilizada |
|---|---|---|
| `SerieDeslizante` | `Add` | `Adicionar` |
| `MotorDeAlarmes` | `Totals` | `ObterTotais` |
| `MotorDeAlarmes` | `ClearDevice` | `LimparDispositivo` |
| `MotorDeAlarmes` | `ActiveCount` | `ContarAtivos` |
| `MonitorSnmp` | `TotalSeries` | `ObterSeriesTotais` |
| `MonitorSnmp` | `PollNow` | `ConsultarAgora` |
| `MonitorSnmp` | `InterfaceSeries` | `ObterSeriesDeInterfaces` |
| `ModeloDeVisaoPrincipal` | comandos em inglês | `EditarDispositivoSelecionadoCommand` e `LimparFormularioDeDispositivoCommand` |
| `AmostradorDeVazao` | `Update` | `Atualizar` |
| `InformacoesDaRede` | `Read` | `Ler` |

## Verificações realizadas
- Busca global nos fontes C# pelas referências antigas listadas: nenhuma ocorrência remanescente.
- Conferência das declarações reais nas classes de serviço e ViewModel.
- Atualização da versão dos projetos para `4.1.0-preview.8`.

## Limitação
Não foi possível executar `dotnet restore`, `dotnet build` ou testes automatizados: o SDK .NET não está instalado no ambiente de trabalho. Portanto, este pacote é uma correção estática direcionada e ainda precisa de compilação no Windows com .NET 10.
