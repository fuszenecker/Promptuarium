using NSubstitute;
using PStudio.Interfaces;
using PStudio.Models;
using PStudio.Presentation;
using PStudio.Services;
using PStudio.ViewModels;
using Promptuarium;

namespace PStudio.Tests.ViewModels;

/// <summary>
/// File / Reload, and noticing that another program changed the file of the tree.
/// </summary>
[TestClass]
public sealed class ReloadTests
{
    private const string Path = "/data/tree.prmt";

    private readonly ITreeFileService files = Substitute.For<ITreeFileService>();
    private readonly IFileDialogService fileDialogs = Substitute.For<IFileDialogService>();
    private readonly IMessageDialogService messages = Substitute.For<IMessageDialogService>();
    private readonly IEditorWindowService windows = Substitute.For<IEditorWindowService>();
    private readonly IViewModelFactory factory = Substitute.For<IViewModelFactory>();
    private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();
    private readonly IFormMemory formMemory = Substitute.For<IFormMemory>();

    // The file on the "disk": its tree and its stamp
    private string[] onDisk = ["a", "b"];
    private FileStamp? stamp = new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 10);

    public ReloadTests()
    {
        factory.CreateContentEditor(Arg.Any<string>()).Returns(call => new ContentEditorViewModel(call.Arg<string>(), fileDialogs, files));
        settings.Settings.Returns(new StudioSettings());
        formMemory.Recall(Arg.Any<string>()).Returns(_ => new FileForms());
        files.LoadAsync(Path).Returns(_ => new Element(null, null, [.. onDisk.Select(text => new Element(Data.FromAsciiString(text), null))]));
        files.GetStamp(Path).Returns(_ => stamp);
    }

    [TestMethod]
    public async Task Reload_IsOnlyForATreeWithAFile()
    {
        MainWindowViewModel sut = Create();
        Assert.IsFalse(sut.ReloadCommand.CanExecute(null));

        await sut.OpenFileAsync(Path);
        Assert.IsTrue(sut.ReloadCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Reload_LoadsTheFileAgain_AndKeepsTheSelection()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.SelectedNode = sut.Root.Children[1];
        onDisk = ["x", "y", "z"];

        await sut.ReloadCommand.ExecuteAsync(null);

        Assert.AreEqual("x y z", Children(sut));
        Assert.AreSame(sut.Root.Children[1], sut.SelectedNode);
        Assert.IsFalse(sut.IsModified);
        Assert.AreEqual($"Reloaded {Path}", sut.StatusText);
        await messages.DidNotReceive().AskReloadAsync(Arg.Any<string>(), Arg.Any<ReloadReason>());
    }

    [TestMethod]
    public async Task Reload_OfAChangedTree_AsksFirst()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.AddChildCommand.Execute(null);
        messages.AskReloadAsync("tree.prmt", ReloadReason.Requested).Returns(false);

        await sut.ReloadCommand.ExecuteAsync(null);

        Assert.AreEqual(3, sut.Root.Children.Count);
        Assert.IsTrue(sut.IsModified);

        messages.AskReloadAsync("tree.prmt", ReloadReason.Requested).Returns(true);
        await sut.ReloadCommand.ExecuteAsync(null);

        Assert.AreEqual("a b", Children(sut));
        Assert.IsFalse(sut.IsModified);
    }

    [TestMethod]
    public async Task UnchangedFile_IsNotReloaded()
    {
        MainWindowViewModel sut = await OpenAsync();
        NodeViewModel root = sut.Root;

        await sut.CheckFileAsync();

        Assert.AreSame(root, sut.Root);
        await files.Received(1).LoadAsync(Path);
    }

    [TestMethod]
    public async Task ChangedFile_IsReloaded_WhenTheTreeHasNoChanges()
    {
        MainWindowViewModel sut = await OpenAsync();
        onDisk = ["c"];
        stamp = stamp!.Value with { Length = 20 };

        await sut.CheckFileAsync();

        Assert.AreEqual("c", Children(sut));
        Assert.AreEqual($"Reloaded {Path}: it was changed by another program", sut.StatusText);
        await messages.DidNotReceive().AskReloadAsync(Arg.Any<string>(), Arg.Any<ReloadReason>());
    }

    [TestMethod]
    public async Task ChangedFile_OfAChangedTree_IsAskedAboutOnce()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.AddChildCommand.Execute(null);
        onDisk = ["c"];
        stamp = stamp!.Value with { LastWriteUtc = stamp.Value.LastWriteUtc.AddSeconds(1) };
        messages.AskReloadAsync("tree.prmt", ReloadReason.ChangedOnDisk).Returns(false);

        await sut.CheckFileAsync();
        await sut.CheckFileAsync();

        Assert.AreEqual(3, sut.Root.Children.Count);
        Assert.IsTrue(sut.IsModified);
        await messages.Received(1).AskReloadAsync("tree.prmt", ReloadReason.ChangedOnDisk);

        // A new change is asked about again
        stamp = stamp!.Value with { Length = 30 };
        messages.AskReloadAsync("tree.prmt", ReloadReason.ChangedOnDisk).Returns(true);
        await sut.CheckFileAsync();

        Assert.AreEqual("c", Children(sut));
        Assert.IsFalse(sut.IsModified);
    }

    [TestMethod]
    public async Task SavedFile_IsNotAChange()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.AddChildCommand.Execute(null);
        files.SaveAsync(Arg.Any<Element>(), Path).Returns(_ =>
        {
            stamp = stamp!.Value with { Length = 99 };
            return Task.CompletedTask;
        });

        await sut.SaveCommand.ExecuteAsync(null);
        await sut.CheckFileAsync();

        Assert.AreEqual(3, sut.Root.Children.Count);
        await files.Received(1).LoadAsync(Path);
    }

    [TestMethod]
    public async Task Save_OverAKeptChange_AsksFirst()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.AddChildCommand.Execute(null);
        stamp = stamp!.Value with { Length = 20 };
        messages.AskReloadAsync("tree.prmt", ReloadReason.ChangedOnDisk).Returns(false);
        await sut.CheckFileAsync();

        messages.AskOverwriteAsync("tree.prmt").Returns(false);
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.IsTrue(sut.IsModified);
        await files.DidNotReceive().SaveAsync(Arg.Any<Element>(), Arg.Any<string>());

        messages.AskOverwriteAsync("tree.prmt").Returns(true);
        await sut.SaveCommand.ExecuteAsync(null);

        Assert.IsFalse(sut.IsModified);
        await files.Received(1).SaveAsync(sut.Root.Element, Path);

        // Overwritten: the next save does not ask
        sut.AddChildCommand.Execute(null);
        await sut.SaveCommand.ExecuteAsync(null);
        await messages.Received(2).AskOverwriteAsync(Arg.Any<string>());
    }

    [TestMethod]
    public async Task Save_OverAChangeNotNoticedYet_AsksFirst()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.AddChildCommand.Execute(null);
        stamp = stamp!.Value with { Length = 20 };
        messages.AskOverwriteAsync("tree.prmt").Returns(false);

        await sut.SaveCommand.ExecuteAsync(null);

        await messages.Received(1).AskOverwriteAsync("tree.prmt");
        await files.DidNotReceive().SaveAsync(Arg.Any<Element>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task Save_OfAnUnchangedFile_DoesNotAsk()
    {
        MainWindowViewModel sut = await OpenAsync();
        sut.AddChildCommand.Execute(null);

        await sut.SaveCommand.ExecuteAsync(null);

        await messages.DidNotReceive().AskOverwriteAsync(Arg.Any<string>());
        await files.Received(1).SaveAsync(sut.Root.Element, Path);
    }

    [TestMethod]
    public async Task DeletedFile_IsTold_AndReloadedWhenItIsThereAgain()
    {
        MainWindowViewModel sut = await OpenAsync();
        stamp = null;

        await sut.CheckFileAsync();

        Assert.IsTrue(sut.IsStatusError);
        Assert.Contains("is not on the disk any more", sut.StatusText);
        Assert.AreEqual("a b", Children(sut));

        onDisk = ["back"];
        stamp = new FileStamp(new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), 5);
        await sut.CheckFileAsync();

        Assert.AreEqual("back", Children(sut));
    }

    [TestMethod]
    public async Task ChangedFile_ThatIsNotValid_IsToldOnce_AndTriedAgainAtTheNextChange()
    {
        MainWindowViewModel sut = await OpenAsync();
        files.LoadAsync(Path).Returns(_ => Task.FromException<Element>(new PromptuariumException("half written")));
        stamp = stamp!.Value with { Length = 11 };

        await sut.CheckFileAsync();
        await sut.CheckFileAsync();

        Assert.IsTrue(sut.IsStatusError);
        Assert.AreEqual("a b", Children(sut));
        // Opened, then tried once: the second check finds the same (not valid) file
        await files.Received(2).LoadAsync(Path);
        await messages.DidNotReceive().ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>());

        files.LoadAsync(Path).Returns(_ => new Element(null, null, new Element(Data.FromAsciiString("done"), null)));
        stamp = stamp!.Value with { Length = 12 };
        await sut.CheckFileAsync();

        Assert.AreEqual("done", Children(sut));
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        MainWindowViewModel sut = Create();
        Assert.IsTrue(await sut.OpenFileAsync(Path));
        return sut;
    }

    private MainWindowViewModel Create()
    {
        return new MainWindowViewModel(files, new ChunkAnalyzer(), new NodeClipboard(), fileDialogs, messages, windows, factory, formMemory, settings);
    }

    private static string Children(MainWindowViewModel sut) => string.Join(" ", sut.Root.Children.Select(child => child.Element.Data.AsAsciiString()));
}
