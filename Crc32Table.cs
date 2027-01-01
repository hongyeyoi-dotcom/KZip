namespace KZip;

/// <summary>计算 ZIP 条目校验值，并按原始顺序合并并行处理的分块结果。</summary>
public static class Crc32Table
{
    private const uint Polynomial = 0xEDB88320u;

    private static readonly uint[] Table = BuildTable();
    private static readonly uint[][] Slicing = BuildSlicing();

    public static uint Update(uint crc, byte value) => Table[(crc ^ value) & 0xFF] ^ (crc >> 8);

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        var i = 0;

        while (data.Length - i >= 8)
        {
            var low = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) ^ crc;
            var high = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[(i + 4)..]);

            crc = Slicing[7][low & 0xFF]
                  ^ Slicing[6][(low >> 8) & 0xFF]
                  ^ Slicing[5][(low >> 16) & 0xFF]
                  ^ Slicing[4][(low >> 24) & 0xFF]
                  ^ Slicing[3][high & 0xFF]
                  ^ Slicing[2][(high >> 8) & 0xFF]
                  ^ Slicing[1][(high >> 16) & 0xFF]
                  ^ Slicing[0][(high >> 24) & 0xFF];

            i += 8;
        }

        for (; i < data.Length; i++)
        {
            crc = Update(crc, data[i]);
        }

        return ~crc;
    }

    public static uint Combine(uint crc1, uint crc2, long length2)
    {
        if (length2 <= 0)
        {
            return crc1;
        }

        Span<uint> odd = stackalloc uint[32];
        Span<uint> even = stackalloc uint[32];

        odd[0] = Polynomial;
        var row = 1u;
        for (var n = 1; n < 32; n++)
        {
            odd[n] = row;
            row <<= 1;
        }

        Square(even, odd);
        Square(odd, even);

        do
        {
            Square(even, odd);
            if ((length2 & 1) != 0)
            {
                crc1 = Times(even, crc1);
            }

            length2 >>= 1;
            if (length2 == 0)
            {
                break;
            }

            Square(odd, even);
            if ((length2 & 1) != 0)
            {
                crc1 = Times(odd, crc1);
            }

            length2 >>= 1;
        }
        while (length2 != 0);

        return crc1 ^ crc2;
    }

    private static void Square(Span<uint> square, ReadOnlySpan<uint> matrix)
    {
        for (var n = 0; n < 32; n++)
        {
            square[n] = Times(matrix, matrix[n]);
        }
    }

    private static uint Times(ReadOnlySpan<uint> matrix, uint vector)
    {
        var sum = 0u;
        for (var i = 0; i < 32; i++)
        {
            if ((vector & 1) != 0)
            {
                sum ^= matrix[i];
            }

            vector >>= 1;
        }

        return sum;
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            var value = (uint)i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? (value >> 1) ^ Polynomial : value >> 1;
            }

            table[i] = value;
        }

        return table;
    }

    private static uint[][] BuildSlicing()
    {
        var tables = new uint[8][];
        tables[0] = Table;

        for (var k = 1; k < 8; k++)
        {
            var previous = tables[k - 1];
            var current = new uint[256];
            for (var i = 0; i < 256; i++)
            {
                current[i] = (previous[i] >> 8) ^ Table[previous[i] & 0xFF];
            }

            tables[k] = current;
        }

        return tables;
    }
}
