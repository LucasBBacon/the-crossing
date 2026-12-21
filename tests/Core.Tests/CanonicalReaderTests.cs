using Crossing.Core.Canonical;
using Xunit;

namespace Crossing.Core.Tests;

public class CanonicalReaderTests
{
    private static Sample Read(byte[] bytes) => CanonicalReader.Deserialize(bytes, Sample.Read);

    private static byte[] Patched(params (int Offset, byte Value)[] patches)
    {
        var bytes = Sample.PinnedBytes;
        foreach (var (offset, value) in patches)
        {
            bytes[offset] = value;
        }

        return bytes;
    }

    [Fact]
    public void Sample_round_trips()
    {
        var read = Read(CanonicalWriter.Serialize(Sample.Pinned));
        Assert.Equal(0x0123456789ABCDEFUL, read.Seed);
        Assert.Equal(-2, read.Tick);
        Assert.Equal("unit.hero", read.Id);
        Assert.Null(read.Absent);
        Assert.Equal(7, read.Present);
        Assert.Equal(new[] { "a", "b" }, read.Tags);
        Assert.Equal(new[] { 3L, -1L }, read.Values);
        Assert.True(read.Flag);
        Assert.Equal(new Inner(255, 1), read.Inner);
        Assert.Equal(Sample.PinnedHex, Convert.ToHexString(CanonicalWriter.Serialize(read)).ToLowerInvariant());
    }

    [Fact]
    public void Every_prefix_of_the_sample_is_rejected()
    {
        var bytes = Sample.PinnedBytes;
        for (var n = 0; n < bytes.Length; n++)
        {
            var prefix = bytes[..n];
            Assert.Throws<CanonicalFormatException>(() => Read(prefix));
        }
    }

    [Fact]
    public void Trailing_bytes_are_rejected() =>
        Assert.Throws<CanonicalFormatException>(() => Read([.. Sample.PinnedBytes, 0x00]));

    [Theory]
    [InlineData(25, 0x02)] // absent tag
    [InlineData(26, 0x02)] // present tag
    [InlineData(65, 0x02)] // bool
    [InlineData(17, 0x80)] // non-ASCII string byte
    public void Malformed_value_is_rejected(int offset, byte value) =>
        Assert.Throws<CanonicalFormatException>(() => Read(Patched((offset, value))));

    [Fact]
    public void Unsorted_set_is_rejected() =>
        Assert.Throws<CanonicalFormatException>(() => Read(Patched((39, 0x62), (44, 0x61))));

    [Fact]
    public void Duplicate_set_ids_are_rejected() =>
        Assert.Throws<CanonicalFormatException>(() => Read(Patched((44, 0x61))));

    [Fact]
    public void Huge_length_is_rejected_without_allocating() =>
        Assert.Throws<CanonicalFormatException>(() => Read(Patched((12, 0xff), (13, 0xff), (14, 0xff), (15, 0xff))));

    [Fact]
    public void Huge_list_count_is_rejected_without_allocating() =>
        Assert.Throws<CanonicalFormatException>(() => Read(Patched((45, 0xff), (46, 0xff), (47, 0xff), (48, 0x7f))));

    [Fact]
    public void Unknown_enum_name_is_rejected()
    {
        var w = new CanonicalWriter();
        w.BeginRecord(1);
        w.String(0, "Neutral");
        w.EndRecord();
        Assert.Throws<CanonicalFormatException>(() => CanonicalReader.Deserialize(w.ToArray(), r =>
        {
            r.BeginRecord(1);
            var f = r.ReadEnum<Faction>(0);
            r.EndRecord();
            return f;
        }));
    }

    [Fact]
    public void Numeric_enum_name_is_rejected()
    {
        var w = new CanonicalWriter();
        w.BeginRecord(1);
        w.String(0, "1");
        w.EndRecord();
        Assert.Throws<CanonicalFormatException>(() => CanonicalReader.Deserialize(w.ToArray(), r =>
        {
            r.BeginRecord(1);
            var f = r.ReadEnum<Faction>(0);
            r.EndRecord();
            return f;
        }));
    }

    // writer refuses empty collection elements, reader must too
    [Fact]
    public void Empty_collection_element_is_rejected()
    {
        // root record of 2 fields: a list of 2 zero-field records, then a UInt64
        // 8 tail bytes keep the count (2) within the bytes left, son only the empty-element rule can reject it
        byte[] bytes = [0x02, 0x00, 0x00, 0x00, 0x2A, 0, 0, 0, 0, 0, 0, 0];
        Assert.Throws<CanonicalFormatException>(() => CanonicalReader.Deserialize(bytes, r =>
        {
            r.BeginRecord(2);
            var list = r.ReadList(0, e => e.ReadRecord(0, n =>
            {
                n.BeginRecord(0);
                n.EndRecord();
                return 0;
            }));
            var tail = r.ReadUInt64(1);
            r.EndRecord();
            return (list, tail);
        }));
    }

    [Fact]
    public void Text_round_trips()
    {
        var w = new CanonicalWriter();
        w.BeginRecord(1);
        w.Text(0, "Ünder");
        w.EndRecord();
        var bytes = w.ToArray();
        Assert.Equal("06000000c39c6e646572", Convert.ToHexString(bytes).ToLowerInvariant());

        Assert.Equal("Ünder", CanonicalReader.Deserialize(bytes, r =>
        {
            r.BeginRecord(1);
            var text = r.ReadText(0);
            r.EndRecord();
            return text;
        }));
    }

    [Theory]
    [InlineData("01000000ff")] // not UTF-8
    [InlineData("02000000c3")] // length beyond the input
    [InlineData("01000000c3")] // truncated sequence
    public void Invalid_text_is_rejected(string hex)
    {
        var bytes = Convert.FromHexString(hex);
        Assert.Throws<CanonicalFormatException>(() => CanonicalReader.Deserialize(bytes, r =>
        {
            r.BeginRecord(1);
            var text = r.ReadText(0);
            r.EndRecord();
            return text;
        }));
    }

    [Fact]
    public void Reader_ordinal_errors_throw()
    {
        var r = new CanonicalReader(Sample.PinnedBytes);
        r.BeginRecord(9);
        Assert.Throws<InvalidOperationException>(() => r.ReadInt32(1));
    }
}