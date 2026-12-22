# Netgatewaysaver 4.1.0-preview.4 — atualização integrada

Esta entrega consolida em um único pacote o código-fonte completo da preview multiplataforma anterior e as correções pontuais da preview.4.

## Correções integradas

- Contrato de consulta Wi-Fi padronizado para `EstadoDaRedeWifi`.
- Implementação Windows de Wi-Fi alinhada ao contrato consumido pelo ViewModel.
- Uso de `bss.Rssi` na integração com ManagedNativeWifi 3.1.0.
- Projeto `Netgatewaysaver.Platform.Windows` direcionado a `net10.0-windows`.

## Preservação

O pacote mantém os projetos Core, Desktop/Avalonia, host WPF, provedor Windows, testes, serviços, modelos, segurança, controles, temas e documentação que já estavam na base completa da preview.4. Não é um patch isolado que exige substituir arquivos manualmente.

## Limite de validação

Esta atualização foi verificada estruturalmente e quanto à integridade do arquivo compactado. Não foi possível executar `dotnet restore`, `dotnet build` ou testes em runtime neste ambiente. Portanto, não declarar os 48 erros do Visual Studio como resolvidos sem receber a lista/saída completa do compilador e executar a compilação em ambiente com .NET 10 SDK.

## Próxima etapa recomendada

No Windows com .NET 10 SDK:

```powershell
dotnet restore .\Netgatewaysaver.slnx --force-evaluate
dotnet build .\Netgatewaysaver.slnx -c Release -v:minimal
```

Guardar a saída completa, incluindo códigos CSxxxx, MSBxxxx e NUxxxx. Corrigir em lotes por causa raiz, sem substituir a base do usuário por uma versão anterior.
