# Etapa 15 — Operação de campo e arquitetura multifabricante

## Objetivo

Disponibilizar o núcleo de ordens de serviço para que equipes de campo registrem atividades vinculadas ao inventário de rede, circuitos, clientes, equipamentos, portas, OLTs, CTOs e enlaces. A etapa também formaliza o ponto de extensão para adaptadores específicos de fabricantes e protocolos.

## Entregas implementadas

- Modelos de ordem de serviço, eventos de histórico, execução, evidência, medição e pendência.
- Fluxo de estados: Aberta, Atribuída, EmDeslocamento, EmExecucao, AguardandoMaterial, AguardandoTerceiro, AguardandoNoc, Concluida, Validada, Rejeitada e Cancelada.
- Serviço de aplicação com validação de transições, vínculo do técnico atribuído, prevenção de auto validação e exigência de execução antes da conclusão.
- Histórico append-only no contrato do repositório: eventos anteriores não são editados pela API do serviço.
- Repositório JSON local com gravação temporária e substituição atômica, limites de tamanho e validação na leitura.
- Repositório em memória para testes e cenários efêmeros.
- Armazenador local de evidências com nome aleatório, lista positiva de extensões/MIME, limite de 50 MiB, SHA-256, streaming, validação inicial de assinatura do conteúdo e bloqueio de caminhos externos.
- Registro de medições com unidade, instrumento, ponto de medição e data UTC. Pode registrar potência óptica, OTDR, temperatura, tensão, corrente, throughput e outras grandezas sem impor limiares universais.
- Permissões RBAC para técnicos, suporte, NOC e administradores.
- Adaptador genérico SNMPv3 para descoberta inicial de sysDescr, sysObjectID, sysName e sysUpTime via MIB-II (estado experimental, sem homologação de hardware).
- Contrato de adaptadores de equipamento e catálogo de protocolos (SNMPv1/v2c/v3, NETCONF, RESTCONF, HTTP API, gNMI, Syslog e streaming telemetry).
- Testes de fluxo, atribuição, histórico, persistência local e armazenamento de evidências adicionados ao conjunto Core.

## Operação dos técnicos

1. NOC ou administrador abre a ordem e vincula os identificadores disponíveis: cliente, circuito, equipamento, porta, OLT, CTO e enlace.
2. NOC atribui a ordem a um técnico.
3. Técnico registra deslocamento e início da execução.
4. Técnico registra o serviço realizado, diagnóstico, solução, medições e evidências.
5. Se houver impedimento, registra pendência com severidade e responsável.
6. Técnico solicita conclusão.
7. NOC ou administrador diferente do técnico responsável valida ou rejeita com justificativa.

O registro identifica autor, perfil, data/hora UTC e sequência do evento. A ordem validada não aceita novas transições no fluxo atual; correções devem ocorrer por novo registro/ordem relacionada, preservando a trilha anterior.

## Segurança e privacidade

- A aplicação deve construir `ServicoDeOrdensDeServico` com o construtor padrão, que usa `SessaoAplicacao.Exigir`. O construtor que recebe callback de autorização é destinado a testes e composição controlada; não deve receber callback permissivo em produção.
- Suporte de campo e suporte técnico podem consultar e documentar ordens atribuídas a si. Atribuição e validação permanecem com NOC/administrador.
- O técnico responsável não valida a própria ordem. O ator operacional informado deve corresponder ao usuário, nome e cargo da sessão autenticada.
- Evidências são armazenadas fora da pasta pública da aplicação. O identificador armazenado não usa o nome enviado pelo usuário.
- A lista permitida atual aceita JPG, PNG, WEBP, PDF, TXT, CSV e JSON. Não aceita executáveis, HTML ou SVG.
- A validação de assinatura cobre cabeçalhos básicos de imagem/PDF e rejeita NUL no cabeçalho dos formatos textuais; ela não substitui parser robusto nem antimalware. SHA-256 fornece integridade/verificação, não confidencialidade. Em produção, proteger o volume com criptografia, ACL por serviço, backup, antivírus/EDR e política de retenção.
- Não armazenar senhas, tokens, chaves privadas ou credenciais de equipamentos em observações ou anexos. Usar referências de cofre de segredos.
- Coordenadas de técnicos e clientes são dados pessoais ou operacionais sensíveis conforme o contexto. Coletar somente quando necessário, com base legal, controle de acesso, retenção e transparência compatíveis com a LGPD.

## Inicialização do serviço

Após o login e a inicialização de `SessaoAplicacao`, a composição local pode usar:

```csharp
var repositorio = new RepositorioJsonDeOrdensDeServico(
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Netgatewaysaver", "Operacao", "ordens.json"));
var ordens = new ServicoDeOrdensDeServico(repositorio);
var evidencias = new ArmazenadorLocalDeEvidencias(
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Netgatewaysaver", "Evidencias"));
```

O construtor padrão valida a sessão e a identidade do ator. A tela deve montar `AtorOperacional` a partir do usuário autenticado, nunca de texto livre informado pelo técnico. O callback de autorização customizado é usado pelos testes; não o usar com autorização vazia na aplicação real.

## Persistência e limites desta entrega

O repositório JSON é adequado a uma instância local/ambiente piloto, com gravação atômica e sincronização dentro do processo. Ele **não** é banco transacional multiusuário, não coordena múltiplas instâncias e não substitui SQL Server/PostgreSQL. Para operação distribuída, implementar repositório SQL com transações, controle otimista por versão, auditoria imutável, outbox transacional, migrações, backup e recuperação.

O armazenador de evidências local é um backend inicial. Para operação distribuída, usar armazenamento de objetos privado (S3 compatível/Azure Blob/MinIO), URLs temporárias de curta duração, varredura antimalware, criptografia e política de retenção.

Os modelos e serviços já estão no Core, mas a tela WPF/Avalonia ainda não está conectada ao serviço, ao repositório ou ao fluxo de upload. Portanto, o núcleo de negócio e persistência local foram implementados; a experiência visual completa de abertura, fila, execução, anexos e validação permanece como próxima integração de UI.

## Arquitetura multifabricante

O Core não deve conter OIDs, caminhos NETCONF, nomes de campos REST ou particularidades de CLI de um fabricante. Um adaptador implementa `IAdaptadorDeEquipamento`, declara protocolos/capacidades, identifica família/modelo/firmware e retorna dados normalizados. `RegistroDeAdaptadoresDeEquipamento` seleciona o adaptador compatível.

O adaptador SNMPv3 genérico já executa a descoberta básica MIB-II sem assumir um fabricante. O contrato não significa que todos os fabricantes já possuem coletor específico pronto. Cada adaptador precisa de implementação e validação por família, versão de firmware, licença e protocolo disponível. Não assumir OIDs universais, comandos CLI ou YANG equivalentes entre modelos. Usar documentação oficial do fabricante, MIB/YANG publicados, RFCs aplicáveis e testes em laboratório antes de habilitar coleta ou configuração.

### Matriz de expansão

| Família | Integração candidata | Observação |
|---|---|---|
| Huawei | SNMPv3, NETCONF/RESTCONF, APIs NMS/iMaster quando disponíveis | Validar modelo, release e permissões |
| ZTE | SNMPv3, NETCONF/RESTCONF ou API NMS | Validar MIB e versão da OLT |
| Nokia | SNMPv3, NETCONF/YANG e APIs de gestão | Validar família e release |
| Cisco | SNMPv3, NETCONF/RESTCONF, gNMI conforme plataforma | Não presumir suporte idêntico em IOS/IOS-XE/NX-OS |
| Juniper | NETCONF/YANG, gNMI e SNMPv3 | Validar Junos e modelo |
| MikroTik | RouterOS API/REST e SNMP | Restringir permissões e expor somente serviços necessários |
| Datacom | SNMPv3, CLI/API/NETCONF conforme produto | Validar linha e release |
| Outros | Adaptador por protocolo e capacidade | Sem dependência do Core |

## Como registrar uma nova medição

Usar grandezas e unidades explícitas, por exemplo `PotenciaRx` / `dBm`, `DistanciaOTDR` / `m`, `Temperatura` / `°C`, `Vazao` / `bit/s`. Preservar instrumento, identificação/calibração quando disponível, ponto de medição e instante UTC. Alarmes devem usar perfis por tecnologia, óptica, fabricante e modelo; não há um único limiar válido para toda GPON, XGS-PON, DWDM ou transceptor.

## Testes e validação

Foram adicionados testes automatizados ao projeto Core para transições, atribuição, auto validação, histórico, reabertura do repositório e integridade do arquivo de evidência. A execução real dos testes e compilação depende do SDK .NET 10; se o ambiente de entrega não tiver `dotnet`, os testes devem ser executados no ambiente de desenvolvimento antes de homologação.

## Próxima etapa recomendada

Conectar o serviço a uma tela de ordens de serviço com fila por técnico/território, anexos com upload, timeline, formulário de medições e painel NOC. Depois, substituir o repositório JSON por SQL e integrar o outbox às plataformas CRM/ITSM/ERP/BI.
