# Preview 56 • Hardware, virtualização e SNMP legado

## Redfish

Escolha as medições Redfish no editor de planos. Informe a URL HTTPS exata do recurso exposto pelo controlador de gerenciamento, sob /redfish/v1/, e o nome da variável de credencial. A variável contém um objeto JSON com usuario e senha de uma conta de leitura. Use um certificado confiável para o nome do controlador.

- Saúde do recurso (Status.HealthRollup ou Status.Health), com verde/OK=2, aviso=1, crítico=0.
- Estado de energia, memória física instalada e contagem de processadores de ComputerSystem.
- Reading e ReadingUnits de recursos Sensor.
- Capacidade, previsão de falha e vida útil restante de Drive.

As propriedades opcionais ausentes ficam sem dados. A saúde em aviso pode ser tratada como crítica configurando mínimo 2. Uma unidade em ReadingUnits depende do recurso e pode precisar de fator ou substituição de unidade no plano. A implementação consulta recursos individuais; não percorre automaticamente toda a hierarquia de hardware.

## Proxmox VE

Informe a URL HTTPS do recurso da API Proxmox sob /api2/json/. Use token de uma conta de leitura com privilégios mínimos no inventário correspondente. A variável NGS_CRED_PROXMOX contém a parte USER@REALM!TOKENID=SECRET, sem incluir o prefixo PVEAPIToken=. A sonda autentica por cabeçalho e verifica TLS.

- Nó, usando nodes/NODE/status (CPU, memória, swap, disco raiz e uptime).
- VM QEMU ou contêiner LXC, usando o endpoint de status/current correspondente (CPU, estado, memória e uptime).
- Storage do nó, usando o recurso storage/STORAGE/status (ocupação).

As respostas dependem das permissões e versões da API. Nenhum método de controle de máquinas ou de escrita no equipamento foi implementado.

## SNMP v1 e v2c distribuídos

Os sensores numéricos das sondas incluem agora SNMPv1 e v2c, além do v3 anterior. Use comunidade no cofre e OID numérico completo. SNMPv2c usa o agrupador introduzido na 55. SNMPv1 consulta individualmente. Versões v1/v2c transmitem a comunidade sem criptografia, portanto restrinja a redes de gerenciamento isoladas, ACLs e comunidades somente leitura. Prefira SNMPv3 nos equipamentos compatíveis.

Referências de integração

- https://redfish.dmtf.org/schemas/
- https://pve.proxmox.com/pve-docs/api-viewer/

Código-fonte cumulativo sobre a 55. O layout enviado pelo usuário foi preservado. Nenhuma consulta, autenticação ou compilação foi executada.
