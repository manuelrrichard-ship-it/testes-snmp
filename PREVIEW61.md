# Preview 61 — fabricantes e descoberta por perfil

Doze sensores distribuídos específicos foram adicionados às 202 opções da Preview 60. São OIDs documentados de Cisco (CPU 5 minutos), Huawei (CPU e memória por entidade), Juniper (CPU, temperatura, buffer por componente) e Gutor (bateria e retificador DC). No caso Gutor, o suporte é direcionado à família Modular DC Charger NMC3 documentada; não extrapolar para todas as retificadoras APC, Gutor ou Schneider.

## Identificação e aplicação de modelo no NOC

- No painel de ativos use Identificar fabricante. A sonda consulta sysObjectID e sysDescr (MIB de sistema) do ativo SNMP selecionado, já autorizado no inventário. O PEN indica o titular da árvore de objetos; não garante modelo, placa ou firmware.
- O perfil usa o PEN e, para Gutor, a descrição indicativa do produto. O agente precisa retornar um dado numérico válido de cada OID para o canal ser oferecido. Tabelas usam índices reais retornados pelo WALK limitado, até seis por coluna; nunca assume índice 1. Até 32 sugestões por ativo. O tempo total de consulta é limitado a 12 s. Resultado parcial ou OID ausente não é tratado como zero.
- Escolha os canais confirmados e salve como grupo multicanal. Definições do catálogo original e sensores manuais permanecem disponíveis. Limites são definidos pelo administrador após confirmar a unidade e o comportamento do equipamento.
- Em Descoberta por modelo marque Identificar e aplicar OIDs confirmados. A execução pode ser única ou recorrente. Somente equipamentos selecionados e com SNMP habilitado participam. A recorrência é explicitamente autorizada e limitada a quatro ativos por central, com orçamento de tempo de 14 s por ciclo de perfis e ordem rotativa. A central headless aplica a mesma regra. O cadastro existente não é removido ou substituído; evita OIDs duplicados e respeita o teto de 2048 sensores. Selecione novamente para desativar.
- Para os tipos distribuídos, use campo v3|índice (Juniper aceita índice composto como 1.1.0.0) ou v3 para escalares. v2c e v1 também são possíveis. Confirme suporte por dispositivo e firmware. Use v3 autenticado e cifrado quando disponível.

## Referências para conferir OIDs

- Registro PEN IANA: https://www.iana.org/assignments/enterprise-numbers/
- Cisco cpmCPUTotal5minRev: https://www.cisco.com/c/pt_br/support/docs/ios-nx-os-software/ios-xr-software/216947-snmp-migration-to-telemetry-on-ios-xr.html
- Huawei hwEntityCpuUsage e hwEntityMemUsage: https://mibs.librenms.org/object/huawei/HUAWEI-ENTITY-EXTENT-MIB/
- Juniper JUNIPER-MIB: https://mibs.librenms.org/object/juniper/JUNIPER-MIB/
- Gutor Modular NMC3, capítulo SNMP GET OIDs: https://productinfo.se.com/gutor_modular/0000649741-gutor-modular-dc-charger-nmc3-user-guide/English/Gutor-Modular-DC-UPS_User-Guide_NMC3_0000649741_01_en_0000649741.xml/$/M_SNMPGETOIDsCPT_0000858830

Os sensores Gutor usam as grandezas indicadas no manual (V, A, %, estado); verifique escala e instância no agente antes de configurar alarmes. Capacidade de bateria calculada não substitui ensaio de bateria. O modelo de retificador depende da família/firmware. Outros fabricantes, como Datacom, Padtec, Vertiv e Delta, devem usar os canais padrão quando implementados ou a biblioteca MIB/OIDs e mapas Modbus autenticados pelo responsável. Ainda não há catálogo proprietário completo desses fabricantes.

Não foi compilado ou executado contra equipamentos. Não exige migração SQL.
