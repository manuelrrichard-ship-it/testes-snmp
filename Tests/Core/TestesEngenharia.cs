using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;

internal static class TestesEngenharia
{
    internal static void Chassi()
    {
        string raiz = InventarioDeChassi.Entidade;
        var itens = InventarioDeChassi.Interpretar(
            [new(raiz+".5.1", new(TipoSnmp.Integer,3)),
             new(raiz+".5.2", new(TipoSnmp.Integer,10)),
             new(raiz+".4.2", new(TipoSnmp.Integer,1)),
             new(raiz+".7.2", new(TipoSnmp.OctetString,Bytes:[0x47,0x45,0x31]))],
            [new(InventarioDeChassi.Alias+".2.0",new(TipoSnmp.ObjectId,Oid:"1.3.6.1.2.1.2.2.1.1.19"))]);
        if (itens.Length != 2 || itens[0].Classe != "Chassi" || itens[1].Pai != 1 || itens[1].Nome != "GE1" ||
            !itens[1].Interfaces.SequenceEqual([19]))
            throw new InvalidOperationException("Hierarquia ou vínculo ENTITY-MIB incorreto.");
    }
    internal static void GradeOptica()
    {
        Guid ativo=Guid.NewGuid();
        var a=new CanalOpticoNoc(Guid.NewGuid(),ativo,"A","Linha","Cliente","TX",193100000,50000,100,"circuito",[]);
        var b=a with {Id=Guid.NewGuid(),Nome="B",FrequenciaMHz=193150000};
        CadastroNoc.ValidarCanaisOpticos(new Cadastro([],[],[],CanaisOpticos:[a,b]));
        if (PainelOptico.Sobrepostos(a,b) || !PainelOptico.Sobrepostos(a,b with {FrequenciaMHz=193125000}) ||
            PainelOptico.Sobrepostos(a,b with {FrequenciaMHz=193125000,Sentido="RX"}))
            throw new InvalidOperationException("Cálculo de sobreposição da grade incorreto.");
        try { CadastroNoc.ValidarCanaisOpticos(new Cadastro([],[],[],CanaisOpticos:[a with {FrequenciaMHz=193101000}])); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Frequência fora da grade aceita.");
    }
    internal static void Ipam()
    {
        var v4=FaixaIpam.Analisar("192.168.10.0/24");
        var p2p=FaixaIpam.Analisar("10.0.0.0/31");
        var v6=FaixaIpam.Analisar("2001:db8::/64");
        if(v4.Formatar(v4.Primeiro)!="192.168.10.1"||v4.Formatar(v4.Ultimo)!="192.168.10.254"||
            p2p.Ultimo-p2p.Primeiro!=1||v6.Ultimo-v6.Primeiro+1!=(System.Numerics.BigInteger.One<<64)||
            !v4.Sobrepoe(FaixaIpam.Analisar("192.168.10.128/25")))
            throw new InvalidOperationException("Cálculo IPAM incorreto.");
    }
}
