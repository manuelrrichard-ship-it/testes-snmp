
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Netgatewaysaver.Services;

public sealed partial class ServicoDeTesteDeVelocidade
{
    private sealed class ConteudoContabilizador : HttpContent
    {
        private const int TamanhoDoBloco = 64 * 1024;

        private static readonly byte[] Chunk = CriarBloco();

        private readonly long _comprimento;
        private readonly ContadorDeBytes _contador;

        public ConteudoContabilizador(
            long length,
            ContadorDeBytes counter)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            ArgumentNullException.ThrowIfNull(counter);

            _comprimento = length;
            _contador = counter;
        }

        private static byte[] CriarBloco()
        {
            var bytes = new byte[TamanhoDoBloco];
            Random.Shared.NextBytes(bytes);
            return bytes;
        }

        protected override Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context)
        {
            return SerializeToStreamAsync(
                stream,
                context,
                CancellationToken.None);
        }

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);

            long restante = _comprimento;

            while (restante > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int quantidade = (int)Math.Min(
                    Chunk.Length,
                    restante);

                await stream.WriteAsync(
                    Chunk.AsMemory(0, quantidade),
                    cancellationToken).ConfigureAwait(false);

                Interlocked.Add(
                    ref _contador.Bytes,
                    quantidade);

                restante -= quantidade;
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _comprimento;
            return true;
        }
    }
}
