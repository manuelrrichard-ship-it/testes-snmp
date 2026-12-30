using System.Globalization;

namespace Netgatewaysaver.Sonda;

internal sealed class FormulaDeSensor
{
    internal const int LimiteTexto=1024;
    private const int LimiteInstrucoes=128,LimiteReferencias=32,LimiteProfundidade=16,LimiteArgumentos=16;
    private enum Codigo { Numero,Valor,Ok,Soma,Subtrai,Multiplica,Divide,Resto,Negativo,
        Igual,Diferente,Menor,MenorIgual,Maior,MaiorIgual,Minimo,Maximo,Media,SomaN,Abs,Raiz,
        Potencia,Porcentagem,Limitar,E,Ou,Nao,Se }
    private readonly record struct Instrucao(Codigo Operacao,double Numero=0,string Id="",int N=0);
    private readonly Instrucao[] programa;
    internal IReadOnlyList<string> Referencias {get;}
    private FormulaDeSensor(Instrucao[] programa,string[] referencias)
    {
        this.programa=programa;
        Referencias=Array.AsReadOnly(referencias);
    }
    internal static bool Tipo(string tipo)=>tipo is "formula.valor" or "formula.estado";

    internal static bool Validar(Medicao m)
    {
        if(!Tipo(m.Tipo)||m.Alvo!=""||m.Porta!=null||m.Segredo!=""||
            m.Tipo=="formula.estado" && (m.Fator!=1 || m.Min!=null || m.Max!=null || m.Unidade is not ("" or "estado")))
            return false;
        _=Analisar(m.Campo);
        return true;
    }

    internal static FormulaDeSensor Analisar(string texto)
    {
        if(string.IsNullOrWhiteSpace(texto)||texto.Length>LimiteTexto||texto.Any(char.IsControl))
            throw Erro("Texto vazio, muito longo ou com caracteres de controle.");
        return new Analisador(texto).Ler();
    }

    private static InvalidDataException Erro(string mensagem)=>new("Fórmula: "+mensagem);
    private static double Finito(double v)=>double.IsFinite(v)?v:throw Erro("Resultado não finito ou operação inválida.");
    private static bool Logico(double v)=>v switch {0=>false,1=>true,_=>throw Erro("Expressão lógica exige 0 ou 1.")};

    internal double Avaliar(Func<string,bool,double> ler)
    {
        ArgumentNullException.ThrowIfNull(ler);
        Span<double> pilha=stackalloc double[LimiteInstrucoes];
        int topo=0;
        foreach(var i in programa)
        {
            if(i.Operacao is Codigo.Numero or Codigo.Valor or Codigo.Ok)
            {
                pilha[topo++]=Finito(i.Operacao==Codigo.Numero?i.Numero:ler(i.Id,i.Operacao==Codigo.Ok));
                continue;
            }
            if(i.N<1||topo<i.N)throw Erro("Pilha inválida.");
            var a=pilha.Slice(topo-i.N,i.N);
            double x=a[0],y=i.N>=2?a[1]:0;
            double resultado;
            switch(i.Operacao)
            {
                case Codigo.Soma: resultado=x+y;break;
                case Codigo.Subtrai: resultado=x-y;break;
                case Codigo.Multiplica: resultado=x*y;break;
                case Codigo.Divide: resultado=y!=0?x/y:throw Erro("Divisão por zero.");break;
                case Codigo.Resto: resultado=y!=0?x%y:throw Erro("Divisão por zero.");break;
                case Codigo.Negativo: resultado=-x;break;
                case Codigo.Igual: resultado=x==y?1:0;break;
                case Codigo.Diferente: resultado=x!=y?1:0;break;
                case Codigo.Menor: resultado=x<y?1:0;break;
                case Codigo.MenorIgual: resultado=x<=y?1:0;break;
                case Codigo.Maior: resultado=x>y?1:0;break;
                case Codigo.MaiorIgual: resultado=x>=y?1:0;break;
                case Codigo.Abs: resultado=Math.Abs(x);break;
                case Codigo.Raiz: resultado=Math.Sqrt(x);break;
                case Codigo.Potencia: resultado=Math.Pow(x,y);break;
                case Codigo.Porcentagem: resultado=y!=0?x/y*100:throw Erro("Divisão por zero.");break;
                case Codigo.Limitar: resultado=y<=a[2]?Math.Clamp(x,y,a[2]):throw Erro("Limites invertidos.");break;
                case Codigo.Minimo: case Codigo.Maximo: case Codigo.Media: case Codigo.SomaN:
                    resultado=i.Operacao is Codigo.Minimo or Codigo.Maximo?x:0;
                    foreach(double v in a)
                    {
                        resultado=i.Operacao switch
                        {
                            Codigo.Minimo=>Math.Min(resultado,v),Codigo.Maximo=>Math.Max(resultado,v),
                            Codigo.Media=>resultado+v/a.Length,_=>resultado+v
                        };
                    }
                    break;
                case Codigo.E: case Codigo.Ou:
                    bool b=i.Operacao==Codigo.E;
                    foreach(double v in a)b=i.Operacao==Codigo.E?b&Logico(v):b|Logico(v);
                    resultado=b?1:0;
                    break;
                case Codigo.Nao: resultado=Logico(x)?0:1;break;
                case Codigo.Se: resultado=Logico(x)?y:a[2];break;
                default: throw Erro("Instrução desconhecida.");
            }
            topo-=i.N;
            pilha[topo++]=Finito(resultado);
        }
        return topo==1?pilha[0]:throw Erro("Expressão incompleta.");
    }

    private sealed class Analisador(string texto)
    {
        private int pos;
        private readonly List<Instrucao> programa=[];
        private readonly HashSet<string> referencias=new(StringComparer.Ordinal);
        private void Espacos(){while(pos<texto.Length && texto[pos]==' ')pos++;}
        private char Atual {get {Espacos();return pos<texto.Length?texto[pos]:'\0';}}
        private bool Aceitar(string token)
        {
            Espacos();
            if(!texto.AsSpan(pos).StartsWith(token,StringComparison.Ordinal))return false;
            pos+=token.Length;return true;
        }
        private void Exigir(string token){if(!Aceitar(token))throw Erro("Esperado "+token+".");}
        private void Emitir(Instrucao i)
        {
            if(programa.Count>=LimiteInstrucoes)throw Erro("Limite de operações excedido.");
            programa.Add(i);
        }
        private static bool Letra(char c)=>char.IsAsciiLetter(c);
        private static bool IdChar(char c)=>char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-';
        private static void Profundidade(int nivel)
        {
            if(nivel>LimiteProfundidade)throw Erro("Expressão muito aninhada.");
        }
        internal FormulaDeSensor Ler()
        {
            Expressao(0);
            if(Atual!='\0')throw Erro("Símbolo inesperado na expressão.");
            if(referencias.Count==0)throw Erro("Informe pelo menos um sensor de origem.");
            return new(programa.ToArray(),referencias.Order(StringComparer.Ordinal).ToArray());
        }
        private void Expressao(int nivel)
        {
            Profundidade(nivel);
            Aditiva(nivel);
            Codigo? op=Aceitar("==")?Codigo.Igual:Aceitar("!=")?Codigo.Diferente:
                Aceitar("<=")?Codigo.MenorIgual:Aceitar(">=")?Codigo.MaiorIgual:
                Aceitar("<")?Codigo.Menor:Aceitar(">")?Codigo.Maior:null;
            if(op is Codigo c){Aditiva(nivel);Emitir(new(c,N:2));}
        }
        private void Aditiva(int nivel)
        {
            Multiplicativa(nivel);
            while(true)
            {
                Codigo? op=Aceitar("+")?Codigo.Soma:Aceitar("-")?Codigo.Subtrai:null;
                if(op is not Codigo c)return;
                Multiplicativa(nivel);Emitir(new(c,N:2));
            }
        }
        private void Multiplicativa(int nivel)
        {
            Unaria(nivel);
            while(true)
            {
                Codigo? op=Aceitar("*")?Codigo.Multiplica:Aceitar("/")?Codigo.Divide:Aceitar("%")?Codigo.Resto:null;
                if(op is not Codigo c)return;
                Unaria(nivel);Emitir(new(c,N:2));
            }
        }
        private void Unaria(int nivel)
        {
            Profundidade(nivel);
            if(Aceitar("+")){Unaria(nivel+1);return;}
            if(Aceitar("-")){Unaria(nivel+1);Emitir(new(Codigo.Negativo,N:1));return;}
            Primaria(nivel);
        }
        private void Primaria(int nivel)
        {
            if(Aceitar("(")){Expressao(nivel+1);Exigir(")");return;}
            char atual=Atual;
            if(char.IsAsciiDigit(atual)||atual=='.'){Numero();return;}
            if(!Letra(atual))throw Erro("Esperado número, função ou parêntese.");
            int inicio=pos;
            while(pos<texto.Length&&Letra(texto[pos]))pos++;
            string nome=texto[inicio..pos];
            Exigir("(");
            if(nome is "valor" or "ok")
            {
                Espacos();inicio=pos;
                while(pos<texto.Length&&IdChar(texto[pos]))pos++;
                string id=texto[inicio..pos];
                if(id.Length is <1 or >96)throw Erro("Identificador de origem inválido.");
                Exigir(")");
                referencias.Add(id);
                if(referencias.Count>LimiteReferencias)throw Erro("Muitos sensores de origem.");
                Emitir(new(nome=="valor"?Codigo.Valor:Codigo.Ok,Id:id));
                return;
            }
            int n=0;
            do
            {
                if(++n>LimiteArgumentos)throw Erro("Muitos argumentos.");
                Expressao(nivel+1);
            }while(Aceitar(","));
            Exigir(")");
            Codigo codigo=nome switch
            {
                "min" when n>=2=>Codigo.Minimo,"max" when n>=2=>Codigo.Maximo,
                "media" when n>=2=>Codigo.Media,"soma" when n>=2=>Codigo.SomaN,
                "abs" when n==1=>Codigo.Abs,"raiz" when n==1=>Codigo.Raiz,
                "potencia" when n==2=>Codigo.Potencia,"porcentagem" when n==2=>Codigo.Porcentagem,
                "limitar" when n==3=>Codigo.Limitar,"e" when n>=2=>Codigo.E,"ou" when n>=2=>Codigo.Ou,
                "nao" when n==1=>Codigo.Nao,"se" when n==3=>Codigo.Se,
                _=>throw Erro("Função desconhecida ou quantidade de argumentos inválida.")
            };
            Emitir(new(codigo,N:n));
        }
        private void Numero()
        {
            int inicio=pos;
            while(pos<texto.Length&&char.IsAsciiDigit(texto[pos]))pos++;
            if(pos<texto.Length&&texto[pos]=='.')
            {
                pos++;while(pos<texto.Length&&char.IsAsciiDigit(texto[pos]))pos++;
            }
            if(pos<texto.Length&&texto[pos] is 'e' or 'E')
            {
                pos++;if(pos<texto.Length&&texto[pos] is '+' or '-')pos++;
                while(pos<texto.Length&&char.IsAsciiDigit(texto[pos]))pos++;
            }
            if(!double.TryParse(texto.AsSpan(inicio,pos-inicio),NumberStyles.Float,CultureInfo.InvariantCulture,out double v)||!double.IsFinite(v))
                throw Erro("Número inválido.");
            Emitir(new(Codigo.Numero,v));
        }
    }
}
