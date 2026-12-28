# Preview 51 • Descoberta e protocolos

## Descoberta controlada

No editor de plano, use Descobrir sub-rede. Informe uma sub-rede IPv4 privada RFC 1918, de /24 até /32. Opcionalmente informe uma porta TCP individual para descobrir hosts que filtram ICMP. Confirme a operação e depois a inclusão dos IPs que responderam. O resultado é inserido no campo Equipamentos do plano. O plano gera os sensores ICMP ao expandir. A operação é iniciada no computador do NOC, requer perfil NOC ou Administrador de Redes, permite uma consulta de cada vez, até 16 destinos em paralelo. Não tenta autenticação, não modifica o inventário sem o fluxo de cadastro e não coleta redes públicas. Um host que não responde pode estar operacional atrás de filtro.

## Protocolos

| Tipo | Configuração |
|---|---|
| SSH · saudação | Host e porta 22. Confirma identificação SSH2 e mede latência. Não autentica. |
| FTP · negociação TLS explícita | Host e porta 21. Confirma AUTH TLS e certificado. |
| FTP · login e PWD | Porta 21, usuário em Campo e variável NGS_CRED_FTP com senha. Faz login somente após TLS e consulta o diretório atual. Não transfere arquivos. |
| MQTT · conexão e PING | Porta 8883, certificado do broker confiável. Usuário opcional em Campo e variável de senha no campo credencial. MQTT 3.1.1, conexão nova por medição. Não publica nem assina tópicos. |
| DNS TCP · latência, número de respostas e TTL | Servidor e porta, Campo no formato exemplo.com.br|A. Aceita A, AAAA, MX, TXT, NS, SOA ou CNAME. Requer respostas do tipo indicado. Não valida DNSSEC. |
| HTTPS · sequência de páginas | URL raiz HTTPS e 2 a 5 caminhos no mesmo servidor, separados por barra vertical. Ex. /login|/status. GET, cookies apenas durante a execução, sem redirecionamento. Bearer opcional. Mede duração total. |

Os sensores integram o catálogo do plano, validação e coletor da sonda, com limites do motor existente. Os serviços que exigem TLS verificam certificados. Preserve a Preview 50 como checkpoint separado. Não foram executadas consultas de rede nem compilação.
