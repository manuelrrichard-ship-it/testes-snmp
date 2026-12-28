# Preview 60 — CLPs, automação industrial, racks e sensores personalizados

Mantém as mudanças visuais e funcionalidades anteriores. Acrescenta leituras reais, opcionais, no editor de planos e nas sondas.

## Modbus TCP

Tipo modbus.leitura. Campo: unidade|função|endereço|formato|ordem. Endereço é o offset de protocolo zero-based (não a notação 40001 do manual). Unidade de 1 a 247. Funções 01/02 (bit), 03/04 (registradores). Formatos bit, u16, i16, u32, i32, f32, u64, i64, f64; ordem be, le, swapwords ou swapbytes (bit usa be). Fator e unidade seguem o sensor normal. Inteiros de 64 bits são projetados em double para o histórico, com perda de exatidão acima do alcance inteiro representável; não usar para faturamento.

O exemplo industrial-e-rack.sensores.json contém endereços **ilustrativos**, não um mapa de registradores de evaporadoras, CLPs ou retificadoras reais. Substitua IP, unidade, função, offset, formato, ordem, escala e limites pelos dados do manual do fabricante.

Para habilitar a leitura configure NGS_MODBUS_ALVOS em uma sonda autorizada, lista CSV de IP:porta IPv4 privada. Exemplo PowerShell:

    $env:NGS_MODBUS_ALVOS = '192.168.50.10:502'

O instalador do serviço captura a variável. Sem essa lista, o coletor não acessa a rede industrial. No máximo oito sensores por IP por plano, período mínimo de 30 s, uma conexão ativa por IP no coletor e espaçamento mínimo de 150 ms. Não há descoberta/varredura automática Modbus, escrita em bobinas, registradores, funções de diagnóstico, alteração de setpoints ou acionamento de máquinas. Configure uma sonda dedicada, segmentação OT/IT, ACLs de leitura, firewalls e autorização do responsável pela automação. Modbus TCP clássico não autentica nem cifra o tráfego; não exponha a porta à Internet. Os intertravamentos e controles permanecem no CLP. Não é sistema de proteção funcional.

## UPS, servidores e sensores de rack

18 sensores UPS-MIB (RFC 1628) para bateria, autonomia, entrada, saída e alarmes; um sensor HOST-RESOURCES-MIB por índice de CPU; dois de armazenamento; um ENTITY-SENSOR-MIB que considera escala, precisão e estado; comparação textual SNMP personalizada.

Para UPS escolha v3, v2c ou v1; métricas por fase usam v3|índice, por exemplo v3|1. A unidade e a escala da MIB são aplicadas internamente. Não presumir que o índice 1 existe. Consulte índices MIB e a documentação do agente. Estado da bateria e fonte são códigos brutos da RFC, não porcentagens; defina limites apropriados. Para ENTITY-SENSOR e HOST-RESOURCES use v3|índice. Valores ausentes ou agente incompatível retornam sem dados. Não se presume que todo UPS, PDU ou retificador implemente estas MIBs.

O sensor snmp.texto usa campo versão|OID|igual/contem/prefixo|texto. Retorna 1 se a comparação ordinal corresponde e 0 caso contrário. Configure mínimo 1 quando o texto for obrigatório. Os sensores numéricos SNMP personalizados e REST/JSON anteriores continuam disponíveis. Nenhuma execução remota arbitrária de script foi introduzida.

Valores de referência: https://www.modbus.org/file/secure/modbusprotocolspecification.pdf ; https://www.rfc-editor.org/rfc/rfc1628 ; https://www.rfc-editor.org/rfc/rfc3433 ; https://www.rfc-editor.org/rfc/rfc2790 .

## Limites e homologação

O suporte a modelos proprietários depende de manual MIB, mapa Modbus, firmware e equipamento real. Redfish e SSH/CIM das versões anteriores continuam disponíveis. Nenhuma nova migração SQL. Não foi compilado nem houve conexão a CLPs, ativos industriais, SNMP ou servidores. Verifique com os equipamentos autorizados do laboratório antes de instalar em produção.
