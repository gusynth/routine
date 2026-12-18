using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace RoutineSetup;

public readonly record struct PayloadOverlayInfo(long BaseLength, long ZipLength);

/// <summary>
/// Reads and writes a bounded ZIP payload appended after the executable with a 24-byte footer:
/// [Int64 LE baseLength][Int64 LE zipLength][ASCII "RTNPAYL1"].
/// </summary>
public static class PayloadOverlay
{
    public const int FooterSize = 24;
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("RTNPAYL1");

    public static bool TryInspect(string? exePath, out PayloadOverlayInfo info)
    {
        info = default;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return false;

        try
        {
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length <= FooterSize)
                return false;

            Span<byte> footer = stackalloc byte[FooterSize];
            fs.Seek(-FooterSize, SeekOrigin.End);
            fs.ReadExactly(footer);

            if (!footer.Slice(16, 8).SequenceEqual(Magic))
                return false;

            var baseLength = BinaryPrimitives.ReadInt64LittleEndian(footer.Slice(0, 8));
            var zipLength = BinaryPrimitives.ReadInt64LittleEndian(footer.Slice(8, 8));

            if (baseLength <= 0 || zipLength <= 0)
                return false;

            if (baseLength + zipLength + FooterSize != fs.Length)
                return false;

            info = new PayloadOverlayInfo(baseLength, zipLength);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static Stream OpenZipStream(string exePath, PayloadOverlayInfo info)
    {
        var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (info.BaseLength <= 0 || info.ZipLength <= 0 || info.BaseLength + info.ZipLength + FooterSize != fs.Length)
                throw new SetupFailure("R-IN-002", "O bloco interno do instalador está corrompido ou incompleto.");
            return new BoundedReadStream(fs, info.BaseLength, info.ZipLength);
        }
        catch
        {
            fs.Dispose();
            throw;
        }
    }

    public static void CopyBaseExecutable(string sourceExePath, PayloadOverlayInfo info, string destinationPath)
    {
        using var src = new FileStream(sourceExePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (info.BaseLength <= 0 || info.BaseLength + info.ZipLength + FooterSize != src.Length)
            throw new SetupFailure("R-IN-002", "O executável base do instalador está inválido.");

        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        CopyExact(src, dst, info.BaseLength);
    }

    public static void WriteCombinedInstaller(string baseExePath, string zipPath, string outputExePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputExePath))!);
        using var baseStream = File.OpenRead(baseExePath);
        using var zipStream = File.OpenRead(zipPath);
        using var output = new FileStream(outputExePath, FileMode.Create, FileAccess.Write, FileShare.None);

        var baseLen = baseStream.Length;
        var zipLen = zipStream.Length;

        baseStream.CopyTo(output);
        zipStream.CopyTo(output);

        Span<byte> footer = stackalloc byte[FooterSize];
        BinaryPrimitives.WriteInt64LittleEndian(footer.Slice(0, 8), baseLen);
        BinaryPrimitives.WriteInt64LittleEndian(footer.Slice(8, 8), zipLen);
        Magic.CopyTo(footer.Slice(16, 8));
        output.Write(footer);
    }

    private static void CopyExact(Stream source, Stream destination, long count)
    {
        var buffer = new byte[1024 * 128];
        var remaining = count;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(buffer.Length, remaining);
            var read = source.Read(buffer, 0, toRead);
            if (read <= 0)
                throw new EndOfStreamException("Arquivo do instalador truncado.");
            destination.Write(buffer, 0, read);
            remaining -= read;
        }
    }

    private sealed class BoundedReadStream : Stream
    {
        private readonly FileStream _inner;
        private readonly long _offset;
        private readonly long _length;
        private long _position;

        public BoundedReadStream(FileStream inner, long offset, long length)
        {
            _inner = inner;
            _offset = offset;
            _length = length;
            _inner.Seek(_offset, SeekOrigin.Begin);
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => Seek(value, SeekOrigin.Begin);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = _length - _position;
            if (remaining <= 0) return 0;
            var toRead = (int)Math.Min(count, remaining);
            var read = _inner.Read(buffer, offset, toRead);
            _position += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var remaining = _length - _position;
            if (remaining <= 0) return 0;
            if (buffer.Length > remaining) buffer = buffer.Slice(0, (int)remaining);
            var read = _inner.Read(buffer);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var next = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            if (next < 0)
                throw new IOException("Tentativa de posicionar antes do início do fluxo.");
            _position = Math.Min(next, _length);
            _inner.Seek(_offset + _position, SeekOrigin.Begin);
            return _position;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
