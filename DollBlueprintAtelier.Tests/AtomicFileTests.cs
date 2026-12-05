using System.IO;
using DollBlueprintAtelier.Services;

namespace DollBlueprintAtelier.Tests;

public class AtomicFileTests
{
    [Fact]
    public void Writes_the_text_and_leaves_no_temporary_file()
    {
        string dir = Directory.CreateTempSubdirectory("dba-atomic").FullName;
        try
        {
            string path = Path.Combine(dir, "a.blueprint.json");
            File.WriteAllText(path, "old");
            AtomicFile.WriteAllText(path, "新しい内容");
            Assert.Equal("新しい内容", File.ReadAllText(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_write_that_fails_part_way_leaves_the_old_file_as_it_was()
    {
        string dir = Directory.CreateTempSubdirectory("dba-atomic").FullName;
        try
        {
            string path = Path.Combine(dir, "a.pdf");
            File.WriteAllText(path, "old");
            Assert.Throws<InvalidOperationException>(() => AtomicFile.Write(path, stream =>
            {
                stream.WriteByte(1);
                throw new InvalidOperationException("broken");
            }));
            Assert.Equal("old", File.ReadAllText(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }
}
