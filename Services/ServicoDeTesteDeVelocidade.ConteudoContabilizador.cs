using System.IO;
using System.Net;
using System.Net.Http;

namespace Netgatewaysaver.Services;

public sealed partial class ServicoDeTesteDeVelocidade
{
    private sealed class ConteudoContabilizador(long length, ContadorDeBytes counter) : HttpContent
    {
        private static readonly byte[] Chunk = CreateChunk();

        private static byte[] CreateChunk()
        {
            var bytes = new byte[64 * 1024];
            Random.Shared.NextBytes(bytes);
            return bytes;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
        {
            long left = length;
            while (left > 0)
            {
                int n = (int)Math.Min(Chunk.Length, left);
                await stream.WriteAsync(Chunk.AsMemory(0, n), ct);
                Interlocked.Add(ref counter.Bytes, n);
                left -= n;
            }
        }

        protected override bool TryComputeLength(out long len)
        {
            len = length;
            return true;
        }
    }
}
