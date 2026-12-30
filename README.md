# Netgatewaysaver — 4.1.0-preview.127

Plataforma de monitoramento e engenharia de redes para operações de ISP, com módulos de inventário, sensores, topologia, telemetria, alarmes e análise de contingência.

Esta distribuição contém o código-fonte da versão Preview 127. É uma versão de prévia, não uma certificação de operação em produção. Recursos dependem de configuração, permissões e compatibilidade com equipamentos reais.

## Requisitos

- SDK .NET 10 para trabalhar com o código-fonte.
- Windows para a interface WPF; os projetos Core, sondas e plataformas possuem requisitos próprios.
- Acesso de rede autorizado aos dispositivos monitorados, com credenciais e protocolos compatíveis.
- Visual Studio com suporte ao .NET 10 ou terminal com `dotnet`.

## Abrir e executar no Windows

1. Extraia o ZIP em uma pasta local.
2. Abra `Netgatewaysaver.slnx` no Visual Studio.
3. Configure o projeto de inicialização adequado ao ambiente.
4. Restaure as dependências e execute o projeto selecionado.

Pelo PowerShell, na pasta do projeto:

```powershell
dotnet restore .\Netgatewaysaver.slnx
dotnet run --project .\Netgatewaysaver.csproj
```

O comando `dotnet run` exige o SDK e as dependências correspondentes; os projetos podem demandar ajustes de configuração específicos. A aplicação WPF requer Windows.

## Funcionalidades e configuração

Consulte `Documentacao/GUIA_DE_USO.md` para o escopo dos módulos e `Documentacao/CONFIGURACAO_E_SEGURANCA.md` para recomendações de implantação.

## Uso responsável

Utilize apenas dispositivos e redes sob sua administração. Prefira SNMPv3 e canais autenticados e criptografados. Não armazene senhas, tokens ou chaves no repositório. Faça validação funcional e de segurança antes de qualquer implantação operacional.
