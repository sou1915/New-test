using System;
using System.Text;

namespace Dugout.Core
{
    /// <summary>
    /// Hand-rolled little-endian binary writer. JsonUtility on a 32,000-player world produces a
    /// multi-megabyte string and a long GC pause on the UI thread; this writes flat arrays into a
    /// byte buffer that can be handed to a background thread and flushed to disk as-is.
    /// </summary>
    public sealed class SaveWriter
    {
        private byte[] _data;
        private int _pos;

        public SaveWriter(int initialCapacity)
        {
            _data = new byte[initialCapacity < 1024 ? 1024 : initialCapacity];
            _pos = 0;
        }

        public int Length { get { return _pos; } }

        private void Need(int bytes)
        {
            if (_pos + bytes <= _data.Length) return;
            int next = _data.Length;
            while (next < _pos + bytes) next *= 2;
            Array.Resize(ref _data, next);
        }

        public byte[] ToArray()
        {
            byte[] result = new byte[_pos];
            Buffer.BlockCopy(_data, 0, result, 0, _pos);
            return result;
        }

        public void Byte(byte v)
        {
            Need(1);
            _data[_pos++] = v;
        }

        public void Bool(bool v)
        {
            Byte(v ? (byte)1 : (byte)0);
        }

        public void Short(short v)
        {
            Need(2);
            _data[_pos++] = (byte)v;
            _data[_pos++] = (byte)(v >> 8);
        }

        public void UShort(ushort v)
        {
            Short(unchecked((short)v));
        }

        public void Int(int v)
        {
            Need(4);
            _data[_pos++] = (byte)v;
            _data[_pos++] = (byte)(v >> 8);
            _data[_pos++] = (byte)(v >> 16);
            _data[_pos++] = (byte)(v >> 24);
        }

        public void Long(long v)
        {
            Need(8);
            for (int i = 0; i < 8; i++) _data[_pos++] = (byte)(v >> (i * 8));
        }

        public void ULong(ulong v)
        {
            Long(unchecked((long)v));
        }

        public void Float(float v)
        {
            Int(BitConverter.ToInt32(BitConverter.GetBytes(v), 0));
        }

        public void String(string v)
        {
            if (string.IsNullOrEmpty(v))
            {
                Int(0);
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(v);
            Int(bytes.Length);
            Need(bytes.Length);
            Buffer.BlockCopy(bytes, 0, _data, _pos, bytes.Length);
            _pos += bytes.Length;
        }

        public void ByteArray(byte[] v, int count)
        {
            Int(count);
            if (count <= 0) return;
            Need(count);
            Buffer.BlockCopy(v, 0, _data, _pos, count);
            _pos += count;
        }

        public void IntArray(int[] v, int count)
        {
            Int(count);
            if (count <= 0) return;
            Need(count * 4);
            Buffer.BlockCopy(v, 0, _data, _pos, count * 4);
            _pos += count * 4;
        }

        public void ShortArray(short[] v, int count)
        {
            Int(count);
            if (count <= 0) return;
            Need(count * 2);
            Buffer.BlockCopy(v, 0, _data, _pos, count * 2);
            _pos += count * 2;
        }

        public void FloatArray(float[] v, int count)
        {
            Int(count);
            if (count <= 0) return;
            Need(count * 4);
            Buffer.BlockCopy(v, 0, _data, _pos, count * 4);
            _pos += count * 4;
        }

        public void Date(GameDate d)
        {
            Int(d.Day);
        }
    }

    /// <summary>Reader counterpart to <see cref="SaveWriter"/>. Field order is the contract.</summary>
    public sealed class SaveReader
    {
        private readonly byte[] _data;
        private int _pos;

        public SaveReader(byte[] data)
        {
            _data = data;
            _pos = 0;
        }

        public int Position { get { return _pos; } }
        public int Length { get { return _data.Length; } }
        public bool AtEnd { get { return _pos >= _data.Length; } }

        public byte Byte()
        {
            return _data[_pos++];
        }

        public bool Bool()
        {
            return _data[_pos++] != 0;
        }

        public short Short()
        {
            short v = (short)(_data[_pos] | (_data[_pos + 1] << 8));
            _pos += 2;
            return v;
        }

        public ushort UShort()
        {
            return unchecked((ushort)Short());
        }

        public int Int()
        {
            int v = _data[_pos] | (_data[_pos + 1] << 8) | (_data[_pos + 2] << 16) | (_data[_pos + 3] << 24);
            _pos += 4;
            return v;
        }

        public long Long()
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v |= (long)_data[_pos + i] << (i * 8);
            _pos += 8;
            return v;
        }

        public ulong ULong()
        {
            return unchecked((ulong)Long());
        }

        public float Float()
        {
            return BitConverter.ToSingle(BitConverter.GetBytes(Int()), 0);
        }

        public string String()
        {
            int len = Int();
            if (len <= 0) return string.Empty;
            string s = Encoding.UTF8.GetString(_data, _pos, len);
            _pos += len;
            return s;
        }

        public byte[] ByteArray()
        {
            int count = Int();
            byte[] result = new byte[count];
            if (count > 0)
            {
                Buffer.BlockCopy(_data, _pos, result, 0, count);
                _pos += count;
            }
            return result;
        }

        public int[] IntArray()
        {
            int count = Int();
            int[] result = new int[count];
            if (count > 0)
            {
                Buffer.BlockCopy(_data, _pos, result, 0, count * 4);
                _pos += count * 4;
            }
            return result;
        }

        public short[] ShortArray()
        {
            int count = Int();
            short[] result = new short[count];
            if (count > 0)
            {
                Buffer.BlockCopy(_data, _pos, result, 0, count * 2);
                _pos += count * 2;
            }
            return result;
        }

        public float[] FloatArray()
        {
            int count = Int();
            float[] result = new float[count];
            if (count > 0)
            {
                Buffer.BlockCopy(_data, _pos, result, 0, count * 4);
                _pos += count * 4;
            }
            return result;
        }

        public GameDate Date()
        {
            return new GameDate(Int());
        }
    }
}
