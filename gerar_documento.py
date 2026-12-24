
from docx import Document
from docx.shared import Cm, Pt, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_CELL_VERTICAL_ALIGNMENT
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.enum.section import WD_SECTION
from datetime import date

ARQUIVO = "Guia_Juridico_Transporte_Contingencia_BGP_ISP.docx"

doc = Document()

secao = doc.sections[0]
secao.top_margin = Cm(2)
secao.bottom_margin = Cm(2)
secao.left_margin = Cm(2.5)
secao.right_margin = Cm(2.5)

azul = "12345A"
ciano = "00A6C7"
cinza = "5B6573"

estilos = doc.styles
estilos["Normal"].font.name = "Arial"
estilos["Normal"].font.size = Pt(10)
estilos["Normal"].font.color.rgb = RGBColor(45, 55, 65)

for nome in ["Heading 1", "Heading 2", "Heading 3"]:
    estilos[nome].font.name = "Arial"
    estilos[nome].font.color.rgb = RGBColor(18, 52, 90)

estilos["Heading 1"].font.size = Pt(17)
estilos["Heading 2"].font.size = Pt(13)
estilos["Heading 3"].font.size = Pt(11)

def fundo_celula(celula, cor):
    tc_pr = celula._tc.get_or_add_tcPr()
    sombreado = OxmlElement("w:shd")
    sombreado.set(qn("w:fill"), cor)
    tc_pr.append(sombreado)

def texto_celula(celula, texto, negrito=False, cor=None):
    celula.text = ""
    p = celula.paragraphs[0]
    r = p.add_run(texto)
    r.bold = negrito
    if cor:
        r.font.color.rgb = RGBColor.from_string(cor)
    celula.vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER

def paragrafo(texto):
    doc.add_paragraph(texto)

def titulo(texto, nivel=1):
    doc.add_heading(texto, level=nivel)

def tabela(cabecalhos, linhas):
    t = doc.add_table(rows=1, cols=len(cabecalhos))
    t.alignment = WD_TABLE_ALIGNMENT.CENTER
    t.style = "Table Grid"

    for i, item in enumerate(cabecalhos):
        texto_celula(t.rows[0].cells[i], item, True, "FFFFFF")
        fundo_celula(t.rows[0].cells[i], azul)

    for linha in linhas:
        celulas = t.add_row().cells
        for i, item in enumerate(linha):
            texto_celula(celulas[i], str(item))
    doc.add_paragraph()

def lista(itens):
    for item in itens:
        doc.add_paragraph(item, style="List Bullet")

# CAPA
p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
p.paragraph_format.space_before = Pt(90)
r = p.add_run("GUIA TÉCNICO-JURÍDICO")
r.bold = True
r.font.size = Pt(25)
r.font.color.rgb = RGBColor.from_string(azul)

p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
r = p.add_run("CONTRATAÇÃO DE TRANSPORTE DE CONTINGÊNCIA\nE REDUNDÂNCIA BGP ENTRE PROVEDORAS")
r.bold = True
r.font.size = Pt(17)
r.font.color.rgb = RGBColor.from_string(ciano)

p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
p.paragraph_format.space_before = Pt(35)
r = p.add_run("Enquadramento regulatório, responsabilidades,\ninterconexão, infraestrutura e recomendações contratuais")
r.font.size = Pt(12)
r.font.color.rgb = RGBColor.from_string(cinza)

p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
p.paragraph_format.space_before = Pt(100)
p.add_run("Brasil\n").bold = True
p.add_run(date.today().strftime("%d/%m/%Y"))

doc.add_page_break()

titulo("Apresentação")
paragrafo(
    "Este documento apresenta uma análise introdutória do modelo em que uma "
    "prestadora de telecomunicações contrata outra empresa para fornecer "
    "capacidade de transporte alternativa, com o objetivo de manter a "
    "continuidade dos serviços em caso de falha no caminho principal."
)
paragrafo(
    "O cenário considerado mantém a prestadora contratante responsável por "
    "seus clientes, prefixos IP, ASN e roteadores de borda. A empresa "
    "contratada fornece o transporte ou a conectividade acordada, conforme "
    "o modelo técnico e comercial definido entre as partes."
)
paragrafo(
    "O material é informativo e não substitui parecer jurídico, análise "
    "regulatória específica ou revisão do contrato por advogado especializado."
)

titulo("1. Descrição do cenário")
paragrafo(
    "A Provedora A possui sua própria rede, clientes, prefixos IP e sistema "
    "autônomo (ASN). Para reduzir o risco de interrupção, contrata a "
    "Provedora B, que possui infraestrutura por um trajeto alternativo."
)
lista([
    "A Provedora A mantém o relacionamento comercial com seus assinantes.",
    "A Provedora B fornece capacidade de transporte ou conectividade.",
    "O circuito alternativo interliga pontos de presença definidos.",
    "A Provedora A mantém o controle de seus roteadores e políticas BGP, "
    "salvo quando outro modelo for expressamente contratado.",
    "O tráfego pode utilizar o caminho alternativo quando o principal falhar."
])

titulo("2. Modelos técnicos e comerciais")
tabela(
    ["Modelo", "Descrição", "Responsabilidade técnica"],
    [
        ["Transporte L2", "Circuito Ethernet entre dois pontos.",
         "A contratante pode manter o roteamento IP e BGP nas próprias pontas."],
        ["Transporte L3", "Conectividade roteada fornecida pela contratada.",
         "As partes definem endereçamento, rotas, filtros e responsabilidades."],
        ["Trânsito IP", "Acesso a destinos da Internet por outra rede.",
         "A contratada recebe e propaga rotas conforme o acordo de trânsito."],
        ["Fibra apagada", "Disponibilização de fibra sem equipamento de transmissão.",
         "A contratante instala e opera os equipamentos ópticos necessários."]
    ]
)

titulo("3. Enquadramento jurídico e regulatório")
paragrafo(
    "A contratação de recursos de rede de outra prestadora pode se enquadrar "
    "como exploração industrial de recursos de telecomunicações, conforme "
    "as características concretas da operação e a regulamentação aplicável."
)
paragrafo(
    "O Regulamento Geral dos Serviços de Telecomunicações, aprovado pela "
    "Resolução Anatel nº 777/2025, contém disposições sobre utilização de "
    "redes e recursos de outras prestadoras. O enquadramento deve ser "
    "confirmado pelo jurídico considerando o serviço efetivamente fornecido."
)
paragrafo(
    "A contratação de capacidade de transmissão, a interconexão de redes, "
    "o compartilhamento de infraestrutura de suporte e o trânsito IP são "
    "relações distintas. Não devem ser tratadas como se fossem juridicamente "
    "idênticas."
)

titulo("4. Autonomia das prestadoras")
paragrafo(
    "No modelo de transporte contratado, a Provedora A não precisa transferir "
    "seus clientes, seu ASN ou a titularidade de seus prefixos à Provedora B. "
    "A relação pode limitar-se ao fornecimento de capacidade e aos serviços "
    "de conectividade descritos no contrato."
)
paragrafo(
    "A Provedora A permanece responsável perante seus usuários pela "
    "prestação do serviço que comercializa, sem prejuízo da responsabilidade "
    "contratual da Provedora B por suas próprias obrigações."
)

titulo("5. ASN, prefixos IP e anúncios BGP")
paragrafo(
    "O Border Gateway Protocol (BGP) permite que sistemas autônomos troquem "
    "informações de roteamento. O contrato deve especificar se a Provedora B "
    "fornecerá somente transporte ou se também atuará como trânsito IP e "
    "propagará os anúncios da Provedora A para outras redes."
)
tabela(
    ["Elemento", "Exemplo ilustrativo"],
    [
        ["ASN da Provedora A", "AS 65010"],
        ["ASN da Provedora B", "AS 65020"],
        ["Prefixo da Provedora A", "203.0.113.0/24"],
        ["Interconexão", "Sessão BGP conforme o modelo contratado"]
    ]
)
paragrafo(
    "Os números acima são exemplos de documentação e não representam "
    "endereços ou ASNs para uso em produção."
)
lista([
    "Definir os prefixos autorizados para anúncio.",
    "Definir o ASN de origem esperado e os caminhos permitidos.",
    "Estabelecer filtros de entrada e saída.",
    "Prever mecanismos de prevenção de vazamento de rotas.",
    "Definir procedimentos de retirada de anúncios no encerramento.",
    "Manter informações de origem e autorização dos prefixos atualizadas."
])
paragrafo(
    "A existência de uma autorização contratual não substitui os requisitos "
    "de titularidade, legitimidade de uso, registros de roteamento e "
    "validações aplicáveis, inclusive RPKI/ROA quando pertinente."
)

titulo("6. Responsabilidade em caso de falha")
tabela(
    ["Parte", "Responsabilidades típicas"],
    [
        ["Provedora A",
         "Operação de sua rede, roteadores, políticas BGP e atendimento aos próprios clientes."],
        ["Provedora B",
         "Disponibilidade do transporte contratado, manutenção, comunicação de incidentes e reparo conforme SLA."],
        ["Ambas",
         "Cooperação operacional, segurança, escalonamento e cumprimento das obrigações assumidas."]
    ]
)
paragrafo(
    "A distribuição de responsabilidades deve ser expressa no contrato. "
    "A contratante não deve presumir que a contratação do transporte "
    "elimina suas obrigações perante seus assinantes ou perante a Anatel."
)

titulo("7. Diversidade física e continuidade")
paragrafo(
    "A redundância lógica não garante, por si só, redundância física. "
    "Dois caminhos BGP podem depender do mesmo duto, poste, cabo, POP, "
    "sala técnica, equipamento ou alimentação elétrica."
)
lista([
    "Identificar os trajetos físicos de cada circuito.",
    "Registrar POPs, salas, racks, dutos, caixas e pontos de passagem.",
    "Identificar trechos compartilhados entre o caminho principal e o alternativo.",
    "Verificar independência de energia e equipamentos.",
    "Executar testes periódicos de failover e retorno ao caminho principal.",
    "Dimensionar a capacidade alternativa para a carga que deverá suportar."
])

titulo("8. SLA e níveis de serviço")
tabela(
    ["Indicador", "O que definir"],
    [
        ["Disponibilidade", "Percentual mensal e método de medição."],
        ["Tempo de reparo", "Prazo de atendimento e restabelecimento."],
        ["Latência", "Limites por trecho e pontos de medição."],
        ["Perda de pacotes", "Limites e critérios de apuração."],
        ["Manutenção", "Aviso prévio, janela e procedimento de emergência."],
        ["Créditos e penalidades", "Consequências para descumprimento do SLA."]
    ]
)
paragrafo(
    "Os valores de SLA devem ser negociados conforme a criticidade, a "
    "capacidade, a distância e a tecnologia do circuito. Não existe um "
    "percentual universal que sirva para todos os contratos."
)

titulo("9. Cláusulas contratuais recomendadas")
lista([
    "Objeto e descrição técnica do serviço.",
    "Pontos de entrega e demarcação de responsabilidades.",
    "Capacidade contratada e possibilidade de expansão.",
    "Identificação dos circuitos e trajetos físicos.",
    "Declaração de pontos de compartilhamento ou dependência comum.",
    "Autorização e limites para interconexão e anúncios BGP.",
    "Políticas de segurança e prevenção de route leaks.",
    "SLA, manutenção, atendimento e escalonamento.",
    "Responsabilidade por danos e descumprimentos.",
    "Confidencialidade e proteção de informações de rede.",
    "Preço, reajuste, cobrança e encargos.",
    "Vigência, rescisão, migração e retirada de anúncios."
])

titulo("10. Checklist para contratação")
lista([
    "Confirmar a regularidade e as autorizações aplicáveis às prestadoras.",
    "Validar o enquadramento regulatório do serviço contratado.",
    "Aprovar o desenho físico e lógico da contingência.",
    "Confirmar a legitimidade dos prefixos e autorizações de roteamento.",
    "Definir o papel da contratada no BGP.",
    "Aprovar filtros e políticas de segurança.",
    "Negociar SLA e procedimentos de incidentes.",
    "Realizar teste de falha controlada.",
    "Documentar evidências e resultados do teste.",
    "Submeter a minuta ao jurídico e à engenharia de redes."
])

titulo("11. Referências normativas e técnicas")
lista([
    "Resolução Anatel nº 777/2025 — Regulamento Geral dos Serviços de Telecomunicações.",
    "Lei nº 13.116/2015 — Lei Geral das Antenas e diretrizes de compartilhamento de infraestrutura de telecomunicações.",
    "RFC 4271 — A Border Gateway Protocol 4 (BGP-4).",
    "RFC 7454 — BGP Operations and Security.",
    "Documentação do Registro.br/NIC.br sobre recursos de numeração e RPKI."
])
paragrafo(
    "Antes da assinatura, conferir a redação consolidada das normas, "
    "eventuais alterações posteriores, regras específicas da modalidade "
    "de serviço e orientações vigentes da Anatel."
)

titulo("12. Conclusão")
paragrafo(
    "A contratação de transporte alternativo de outra prestadora pode ser "
    "uma solução técnica e comercial para aumentar a resiliência de uma "
    "rede ISP. A Provedora A pode preservar sua autonomia operacional, "
    "seus clientes, ASN e prefixos, desde que o modelo de interconexão "
    "e anúncio esteja corretamente estruturado."
)
paragrafo(
    "O sucesso da solução depende da combinação de contrato adequado, "
    "enquadramento regulatório correto, diversidade física comprovada, "
    "políticas BGP seguras, capacidade suficiente e testes operacionais."
)

# AVISO
doc.add_page_break()
titulo("Aviso jurídico")
paragrafo(
    "Este documento tem finalidade educacional e de apoio à discussão "
    "técnica e comercial. Não constitui parecer jurídico, consultoria "
    "regulatória ou garantia de conformidade. A aplicação das normas "
    "depende dos fatos, da modalidade de serviço, das autorizações das "
    "empresas e das condições concretas da contratação. A minuta final "
    "deve ser revisada por advogado com experiência em telecomunicações "
    "e, quando necessário, por especialista regulatório."
)

# CABEÇALHO E RODAPÉ
for secao in doc.sections:
    cab = secao.header.paragraphs[0]
    cab.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    r = cab.add_run("GUIA TÉCNICO-JURÍDICO | ISP")
    r.font.size = Pt(8)
    r.font.color.rgb = RGBColor.from_string(cinza)

    rod = secao.footer.paragraphs[0]
    rod.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r = rod.add_run("Material informativo — Revisão jurídica necessária")
    r.font.size = Pt(8)
    r.font.color.rgb = RGBColor.from_string(cinza)

doc.save(ARQUIVO)
print(f"Documento criado com sucesso: {ARQUIVO}")
