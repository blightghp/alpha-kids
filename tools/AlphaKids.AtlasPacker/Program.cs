using System.Text;

namespace AlphaKids.AtlasPacker;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            // Mensagens em pt-BR com acentos: força UTF-8 (sem BOM) em vez da página de código OEM do console.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Sem console associado (saída redirecionada por um host): mantém a codificação padrão.
        }

        return AtlasPackerCli.Run(args, Console.Out, Console.Error);
    }
}
