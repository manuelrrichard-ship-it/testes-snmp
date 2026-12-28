# Preview 36 — Propagação de impacto óptico

- Adicionado `PropagadorDeImpactoOptico` para identificar pontos físicos pais e portas associadas a uma medição óptica, usando apenas as conexões diretamente correlacionadas pelo inventário.
- A saída distingue vínculos confirmados dos inferidos e relata portas sem cadastro.
- `IntegradorDeIncidentesOpticos` passa a incluir o resultado de propagação e os identificadores dos pontos físicos no evento persistido.
- Não altera BGP, MPLS, OSPF, configurações ou interfaces.
- Limitações: o identificador do ponto físico pai pode representar placa, rack ou equipamento conforme a qualidade do cadastro. Não há propagação transitiva por dependências de serviços, consulta de FIB ou prova de queda operacional.
- Pendências: integração ao host e painel NOC, outbox durável para transições de alarmes, recuperação após reinício, build e testes de integração reais.
- Auditoria: a deduplicação óptica permanece baseada em origem/elemento/métrica; falhas de persistência posteriores à avaliação ainda podem perder a transição. Não homologado para produção.
