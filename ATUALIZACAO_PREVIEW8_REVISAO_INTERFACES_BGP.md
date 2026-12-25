# Atualização preview.8 — interfaces, BGP e contingência

- A aba Interfaces agora mantém a visualização do computador local e oferece uma segunda visão para interfaces de equipamentos do inventário via SNMP.
- A seleção de equipamento reutiliza o inventário e a coleta SNMP já existente; selecionar uma porta também atualiza o gráfico de tráfego.
- A tabela BGP ganhou mais espaço, colunas de equipamento/seleção, fonte monoespaçada para endereços e AS_PATH e destaque da melhor rota.
- O tema recebeu ajustes de contraste e linhas alternadas para leitura de tabelas.
- A coleta IF-MIB só usa contadores HC quando entrada e saída estão disponíveis, evitando saída artificialmente zerada por exposição parcial da MIB.
- A revisão técnica completa está em `Documentacao/REVISAO_TECNICA_2026-12-24_INTERFACES_BGP_CONTINGENCIA.md`.

**Atenção:** a validação XML foi executada, mas build/testes .NET não foram executados neste ambiente porque o SDK/MSBuild não está instalado. Consulte a seção de validação pendente do relatório antes de liberar esta revisão.
