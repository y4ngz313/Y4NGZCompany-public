using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Unity.Netcode
{
    // #1684: byte-backed stand-ins for the two Netcode buffers QuotaRoundEndReportCodec uses, so the
    // round-end report's wire layout round-trips here as real bytes. They model the real buffers'
    // contract: little-endian values; WriteValueSafe/ReadValueSafe bounds-checked, the reader throwing
    // OverflowException past the end; TryBeginRead(n) false when fewer than n bytes remain; and the
    // unchecked ReadByte only inside the window the last TryBeginRead opened (the real reader enforces
    // that in development builds and reads garbage past the buffer in release).
    internal struct FastBufferWriter : IDisposable
    {
        private readonly List<byte> _bytes;

        internal FastBufferWriter(int initialSize)
        {
            _bytes = new List<byte>(Math.Max(0, initialSize));
        }

        internal int Length => _bytes.Count;

        internal void WriteValueSafe(byte value) => _bytes.Add(value);

        internal void WriteValueSafe(ushort value)
        {
            Span<byte> buffer = stackalloc byte[sizeof(ushort)];
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
            Append(buffer);
        }

        internal void WriteValueSafe(int value)
        {
            Span<byte> buffer = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
            Append(buffer);
        }

        internal void WriteValueSafe(float value)
        {
            Span<byte> buffer = stackalloc byte[sizeof(float)];
            BinaryPrimitives.WriteSingleLittleEndian(buffer, value);
            Append(buffer);
        }

        internal byte[] ToArray() => _bytes.ToArray();

        public void Dispose()
        {
        }

        private void Append(ReadOnlySpan<byte> buffer)
        {
            foreach (byte value in buffer)
                _bytes.Add(value);
        }
    }

    internal struct FastBufferReader : IDisposable
    {
        private readonly byte[] _buffer;
        private int _position;
        private int _allowedReadMark;

        internal FastBufferReader(byte[] buffer)
        {
            _buffer = buffer ?? Array.Empty<byte>();
            _position = 0;
            _allowedReadMark = 0;
        }

        internal int Length => _buffer.Length;

        internal int Position => _position;

        internal bool TryBeginRead(int bytes)
        {
            if (_position + bytes > _buffer.Length)
                return false;

            _allowedReadMark = _position + bytes;
            return true;
        }

        internal void ReadByte(out byte value)
        {
            if (_position + 1 > _allowedReadMark)
                throw new OverflowException("Attempted to read without first calling TryBeginRead()");

            value = _buffer[_position++];
        }

        internal void ReadValueSafe(out byte value)
        {
            value = Take(sizeof(byte))[0];
        }

        internal void ReadValueSafe(out ushort value)
        {
            value = BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));
        }

        internal void ReadValueSafe(out int value)
        {
            value = BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));
        }

        internal void ReadValueSafe(out float value)
        {
            value = BinaryPrimitives.ReadSingleLittleEndian(Take(sizeof(float)));
        }

        public void Dispose()
        {
        }

        private ReadOnlySpan<byte> Take(int bytes)
        {
            if (!TryBeginRead(bytes))
                throw new OverflowException("Reading past the end of the buffer");

            var span = new ReadOnlySpan<byte>(_buffer, _position, bytes);
            _position += bytes;
            return span;
        }
    }
}
