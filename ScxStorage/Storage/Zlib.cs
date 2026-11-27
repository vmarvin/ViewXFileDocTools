// Minimal zlib framing (RFC 1950) around the raw deflate stream of System.IO.Compression.
using System;
using System.IO;
using System.IO.Compression;

namespace ScxStorage.Storage
{
    /// <summary>zlib wrapper: two header bytes, a raw deflate stream and an Adler-32 checksum.</summary>
    internal static class Zlib
    {
        public static byte[] Inflate(byte[] data, int offset, int count)
        {
            if (count < 2) throw new FormatException("zlib stream is too short (" + count + " bytes)");
            using (var input = new MemoryStream(data, offset + 2, count - 2, false))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                deflate.CopyTo(output);
                return output.ToArray();
            }
        }

        /// <summary>Compresses with the default level and the conventional 0x78 0x9C header.</summary>
        public static byte[] Deflate(byte[] payload)
        {
            using (var output = new MemoryStream())
            {
                output.WriteByte(0x78);
                output.WriteByte(0x9C);
                using (var deflate = new DeflateStream(output, CompressionMode.Compress, true))
                {
                    deflate.Write(payload, 0, payload.Length);
                }
                uint checksum = Adler32(payload);
                output.WriteByte((byte)(checksum >> 24));
                output.WriteByte((byte)(checksum >> 16));
                output.WriteByte((byte)(checksum >> 8));
                output.WriteByte((byte)checksum);
                return output.ToArray();
            }
        }

        private static uint Adler32(byte[] data)
        {
            const uint Modulus = 65521;
            uint a = 1, b = 0;
            for (int i = 0; i < data.Length; i++)
            {
                a = (a + data[i]) % Modulus;
                b = (b + a) % Modulus;
            }
            return (b << 16) | a;
        }
    }
}
