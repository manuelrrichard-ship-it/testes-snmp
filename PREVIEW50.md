# Preview 50 • Plantão móvel

Esta entrega usa como base o ZIP enviado pelo usuário com a interface Linkvia/Cyberpunk da Preview 49, preservando os arquivos de layout e estilo WPF, Avalonia e NOC.

## Painel instalável

O painel existente em HTTPS (--painel da sonda) oferece instalação pelo navegador, busca por sensor, filtro de pendências e avisos locais durante a consulta. Use certificado confiável no dispositivo, VPN ou rede de gerenciamento e lista explícita de origens. O cache do service worker contém exclusivamente a interface pública. As respostas de /resumo, chaves e medições não são armazenadas no cache. Continue usando a configuração de chaves e leitor por POP da Preview 42.

## Aplicativo nativo opcional

Netgatewaysaver.Movel é um projeto .NET 10 MAUI separado da solução do Windows. Use os workloads correspondentes no Visual Studio. O alvo Android funciona com o ambiente Android configurado, e iOS exige macOS com Xcode e configuração de assinatura. Abra o projeto móvel separadamente. Informe o endereço HTTPS raiz do painel de plantão e a chave de leitura. A tela mostra o último ciclo, a idade da coleta, SLA, cobertura, busca e pendências. O armazenamento opcional é SecureStorage do sistema operacional. O aplicativo consulta enquanto está ativo e suspende a atualização em segundo plano. O projeto é código-fonte, ainda sem APK/IPA, homologação ou publicação em loja.

## Alertas em segundo plano

Configure opcionalmente NGS_NTFY_URL com a URL HTTPS do tópico privado do servidor ntfy e NGS_NTFY_TOKEN com token de publicação. Utilize ACLs no servidor, tokens distintos para publicação e leitura, e o cliente ntfy no dispositivo com credenciais de leitura. A fila persistente existente entrega o aviso. O corpo contém somente a severidade e a instrução de abrir o painel. A distribuição em segundo plano é responsabilidade do servidor e cliente ntfy configurados. O aplicativo MAUI não implementa APNs/FCM diretamente.

Documentação do protocolo de publicação: https://docs.ntfy.sh/publish/

## Atualização

Preserve banco e cofre. Extraia em uma pasta nova. Atualize o esquema 011 caso ainda não tenha aplicado a Preview 48. Os arquivos de build antigos e o ZIP legado contido no ZIP enviado foram omitidos. Foi feita revisão estática das fontes e rotas. Não houve compilação.
