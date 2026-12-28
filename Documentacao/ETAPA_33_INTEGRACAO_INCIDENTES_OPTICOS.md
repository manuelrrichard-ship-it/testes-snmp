# Preview 33 — Integração de alarmes ópticos com incidentes

Novo serviço `IntegradorDeIncidentesOpticos`: recebe leitura, política óptica, portas, conexões e enlaces; utiliza os avaliadores existentes; somente abre/atualiza incidente após transição confirmada para Warning/Critical. Mantém o impacto físico separado da conclusão sobre indisponibilidade. Não executa SNMP SET, SSH, NETCONF, BGP ou MPLS.

## Limitações e próximas integrações

- O serviço está disponível para ser chamado pelo motor de coleta, mas não foi ligado ao host WPF/Avalonia ou ao painel NOC.
- A chave de correlação do repositório de incidentes depende da mensagem normalizada; variações de potência podem criar incidentes diferentes. É necessária uma chave estável baseada em elemento+métrica+classe de falha e tratamento de recuperação.
- Requer persistir e reconciliar estados de alarmes após reinício, mapear serviços/cliente/POP e avaliar redundância real antes de qualquer recomendação operacional.
- ExportadorOperacionalCompleto já fornece CSV corporativo genérico protegido por RBAC; conectores Microsoft Graph, Power BI e CRM devem ser tratados como integrações distintas com OAuth e permissões mínimas.
- Compilação e testes .NET não executados neste ambiente: SDK ausente.
