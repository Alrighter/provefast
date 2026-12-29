namespace Provefast.Tests;

public class GitTests
{
    [Fact]
    public async Task Snapshot_holds_uncommitted_work_and_leaves_the_repository_alone()
    {
        using var repository = new SampleRepository();
        repository.Write("Lib/Work.cs", SampleRepository.Work(1, 1));
        repository.Git("add", "Lib/Work.cs");
        repository.Write("Lib/Work.cs", SampleRepository.Work(2, 2));
        repository.Write("Lib/New.cs", "class New;");
        var status = repository.Git("status", "--porcelain=v2");
        var staged = repository.Git("diff", "--cached");

        var git = (await Provefast.Git.Find(repository.Root))!;
        var tree = await git.SnapshotTree(keepObjects: true);

        Assert.Contains("Lib/New.cs", repository.Git("ls-tree", "-r", "--name-only", tree));
        Assert.Contains("i < 2;", repository.Git("show", $"{tree}:Lib/Work.cs"));
        Assert.Equal(status, repository.Git("status", "--porcelain=v2"));
        Assert.Equal(staged, repository.Git("diff", "--cached"));
    }

    [Fact]
    public async Task Hash_follows_code_and_not_documents()
    {
        using var repository = new SampleRepository();
        var git = (await Provefast.Git.Find(repository.Root))!;
        var committed = await git.SourceHash("HEAD");
        Assert.Equal(committed, await git.SourceHash());

        repository.Write("README.md", "other");
        repository.Write(".claude/settings.json", "{}");
        Assert.Equal(committed, await git.SourceHash());

        repository.Write("Lib/New.cs", "class New;");
        var changed = await git.SourceHash();
        Assert.NotEqual(committed, changed);
        repository.Commit();
        Assert.Equal(changed, await git.SourceHash());
    }

    [Fact]
    public async Task Base_is_the_common_commit()
    {
        using var repository = new SampleRepository();
        var start = repository.Git("rev-parse", "HEAD").Trim();
        repository.Git("checkout", "-q", "-b", "feature");
        repository.Write("Lib/New.cs", "class New;");
        repository.Commit();
        repository.Git("checkout", "-q", "main");
        repository.Write("Lib/Other.cs", "class Other;");
        repository.Commit();
        repository.Git("checkout", "-q", "feature");

        var git = (await Provefast.Git.Find(repository.Root))!;
        Assert.Equal(("main", start), await git.ResolveBase(null));
        Assert.Equal(("main", start), await git.ResolveBase("main"));
        await Assert.ThrowsAsync<ProvefastException>(() => git.ResolveBase("missing"));
    }

    [Fact]
    public async Task Without_a_known_branch_the_base_must_be_given()
    {
        using var repository = new SampleRepository();
        repository.Git("branch", "-m", "trunk");
        var git = (await Provefast.Git.Find(repository.Root))!;
        Assert.Contains("--base", (await Assert.ThrowsAsync<ProvefastException>(() => git.ResolveBase(null))).Message);
    }
}
