using NSubstitute;
using PStudio.Interfaces;
using PStudio.Models;
using PStudio.Presentation;
using PStudio.Services;
using PStudio.ViewModels;
using Promptuarium;
using Promptuarium.Serializer;

namespace PStudio.Tests.ViewModels;

/// <summary>
/// Indent and Outdent in the serializer view: a value goes into the object or the array before it (as its last member or
/// element), or out of its object or array (after it); in an array it is an element, in an object a member with its
/// name, or with a new one when its name is taken or it had none. The tree stays serializable.
/// </summary>
[TestClass]
public sealed class SerializerIndentTests
{
    // The members of the root of Doc, by their indexes
    private const int Title = 0, Box = 1, Numbers = 2, Empty = 3, NoItems = 4, Grid = 5, Last = 6;

    private readonly ITreeFileService files = Substitute.For<ITreeFileService>();
    private readonly IFileDialogService fileDialogs = Substitute.For<IFileDialogService>();
    private readonly IViewModelFactory factory = Substitute.For<IViewModelFactory>();
    private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();
    private readonly IFormMemory formMemory = Substitute.For<IFormMemory>();

    public SerializerIndentTests()
    {
        factory.CreateContentEditor(Arg.Any<string>()).Returns(call => new ContentEditorViewModel(call.Arg<string>(), fileDialogs, files));
        settings.Settings.Returns(new StudioSettings());
        formMemory.Recall(Arg.Any<string>()).Returns(_ => new FileForms());
    }

    public sealed class Doc
    {
        public string Title { get; set; } = "t";

        public BoxValue Box { get; set; } = new();

        public List<int> Numbers { get; set; } = [1, 2];

        public Nothing Empty { get; set; } = new();

        public List<string> NoItems { get; set; } = [];

        public List<List<int>> Grid { get; set; } = [[1], [2, 3]];

        public int Last { get; set; } = 9;
    }

    public sealed class BoxValue
    {
        public int A { get; set; } = 1;

        public string B { get; set; } = "b";

        public InnerValue Inner { get; set; } = new();
    }

    public sealed class InnerValue
    {
        public bool C { get; set; } = true;
    }

    public sealed class Nothing
    {
    }

    // ---------------------------------------------------------------- when they can run

    [TestMethod]
    [DataRow(new[] { Title }, false, false, DisplayName = "the first member of the root")]
    [DataRow(new[] { Box }, false, false, DisplayName = "after a string")]
    [DataRow(new[] { Numbers }, true, false, DisplayName = "after an object")]
    [DataRow(new[] { Empty }, true, false, DisplayName = "after an array")]
    [DataRow(new[] { NoItems }, true, false, DisplayName = "after an empty object")]
    [DataRow(new[] { Grid }, true, false, DisplayName = "after an empty array")]
    [DataRow(new[] { Last }, true, false, DisplayName = "after an array of arrays")]
    [DataRow(new[] { Box, 0 }, false, true, DisplayName = "the first member of an object")]
    [DataRow(new[] { Box, 2 }, false, true, DisplayName = "an object after a string, in an object")]
    [DataRow(new[] { Box, 2, 0 }, false, true, DisplayName = "two levels deep")]
    [DataRow(new[] { Numbers, 1 }, false, true, DisplayName = "an element after a number")]
    [DataRow(new[] { Grid, 1 }, true, true, DisplayName = "an array after an array, in an array")]
    public void Commands_CanRun_OnlyWhereTheyMoveTheValue(int[] path, bool indent, bool outdent)
    {
        MainWindowViewModel sut = Open();
        sut.SelectedSerializerNode = At(sut, path);

        Assert.AreEqual(indent, sut.SerializerIndentCommand.CanExecute(null), "Indent");
        Assert.AreEqual(outdent, sut.SerializerOutdentCommand.CanExecute(null), "Outdent");
    }

    [TestMethod]
    public void Commands_CanNotRun_OnTheRoot_NorWithoutASelection()
    {
        MainWindowViewModel sut = Open();

        sut.SelectedSerializerNode = sut.SerializerRoots[0];
        Assert.IsFalse(sut.SerializerIndentCommand.CanExecute(null));
        Assert.IsFalse(sut.SerializerOutdentCommand.CanExecute(null));

        sut.SelectedSerializerNode = null;
        Assert.IsFalse(sut.SerializerIndentCommand.CanExecute(null));
        Assert.IsFalse(sut.SerializerOutdentCommand.CanExecute(null));
    }

    [TestMethod]
    public void Commands_TellWhenTheyCanRun_AsTheSelectionChanges()
    {
        MainWindowViewModel sut = Open();
        int indent = 0, outdent = 0;
        sut.SerializerIndentCommand.CanExecuteChanged += (_, _) => indent++;
        sut.SerializerOutdentCommand.CanExecuteChanged += (_, _) => outdent++;

        sut.SelectedSerializerNode = At(sut, Box, 0);

        Assert.IsGreaterThan(0, indent);
        Assert.IsGreaterThan(0, outdent);
    }

    [TestMethod]
    public void Commands_TellWhenTheyCanRun_AfterAMove()
    {
        MainWindowViewModel sut = Open();
        sut.SelectedSerializerNode = At(sut, Numbers);
        Assert.IsFalse(sut.SerializerOutdentCommand.CanExecute(null));

        sut.SerializerIndentCommand.Execute(null);

        // In Box now, after Inner: it can go out again, and into Inner
        Assert.IsTrue(sut.SerializerOutdentCommand.CanExecute(null));
        Assert.IsTrue(sut.SerializerIndentCommand.CanExecute(null), "Inner, an object, is before it in Box");
    }

    // ---------------------------------------------------------------- Indent

    [TestMethod]
    public void Indent_IntoAnObject_MakesTheValueItsLastMember_WithItsName()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel box = At(sut, Box);
        sut.SelectedSerializerNode = At(sut, Numbers);

        sut.SerializerIndentCommand.Execute(null);

        Assert.HasCount(6, sut.SerializerRoots[0].Children);
        Assert.HasCount(4, box.Children);
        SerializerNodeViewModel moved = box.Children[^1];
        Assert.AreEqual("Numbers", moved.NameText);
        Assert.IsTrue(moved.IsMember);
        CollectionAssert.AreEqual(new[] { "1", "2" }, moved.Children.Select(child => child.ValueText).ToArray());
        AssertValid(sut);
    }

    [TestMethod]
    public void Indent_IntoAnArray_MakesTheValueItsLastElement_WithoutAName()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel numbers = At(sut, Numbers);
        sut.SelectedSerializerNode = At(sut, Empty);

        sut.SerializerIndentCommand.Execute(null);

        Assert.HasCount(3, numbers.Children);
        SerializerNodeViewModel moved = numbers.Children[2];
        Assert.IsFalse(moved.IsMember);
        Assert.AreEqual("[2]", moved.Label);
        Assert.AreEqual(string.Empty, moved.NameText);
        Assert.AreEqual(0, moved.Holder.Element.Data.Length, "an ITEM holder has no data");
        Assert.AreEqual(SerializerEditing.ItemTag, moved.Holder.Element.MetaData.Span[0]);
        AssertValid(sut);
    }

    [TestMethod]
    public void Indent_IntoAnEmptyObject_AndAnEmptyArray()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel empty = At(sut, Empty);

        sut.SelectedSerializerNode = At(sut, NoItems);
        sut.SerializerIndentCommand.Execute(null);
        Assert.AreEqual("NoItems", empty.Children.Single().NameText);
        Assert.IsTrue(empty.IsExpanded, "the object is opened, so that the moved value is seen");

        // Grid is after Empty now
        SerializerNodeViewModel grid = At(sut, Empty + 1);
        Assert.AreEqual("Grid", grid.NameText);
        sut.SelectedSerializerNode = grid;
        sut.SerializerIndentCommand.Execute(null);

        Assert.AreEqual("Grid", empty.Children[^1].NameText, "Empty is an object: Grid is its member");
        AssertValid(sut);
    }

    [TestMethod]
    public void Indent_OfAnArray_IntoTheArrayBeforeIt_InAnArray()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel grid = At(sut, Grid);
        sut.SelectedSerializerNode = grid.Children[1];

        sut.SerializerIndentCommand.Execute(null);

        Assert.HasCount(1, grid.Children);
        SerializerNodeViewModel first = grid.Children[0];
        CollectionAssert.AreEqual(new[] { "1", string.Empty }, first.Children.Select(child => child.ValueText).ToArray());
        CollectionAssert.AreEqual(new[] { "2", "3" }, first.Children[1].Children.Select(child => child.ValueText).ToArray());
        Assert.IsFalse(first.Children[1].IsMember);
        AssertValid(sut);
    }

    [TestMethod]
    public void Indent_OfAMemberWhoseNameIsTaken_GivesItANewName_RegardlessOfCase()
    {
        MainWindowViewModel sut = Open();
        Rename(At(sut, Numbers), "a");
        sut.SelectedSerializerNode = At(sut, Numbers);

        sut.SerializerIndentCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { "A", "B", "Inner", "a2" }, At(sut, Box).Children.Select(child => child.NameText).ToArray());
        AssertValid(sut);
    }

    // ---------------------------------------------------------------- Outdent

    [TestMethod]
    public void Outdent_PutsTheValueAfterItsObject_OneLevelUp()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel box = At(sut, Box);
        SerializerNodeViewModel inner = box.Children[2];
        sut.SelectedSerializerNode = inner.Children[0];

        sut.SerializerOutdentCommand.Execute(null);

        // Into Box, after Inner: not into the root
        Assert.HasCount(7, sut.SerializerRoots[0].Children);
        CollectionAssert.AreEqual(new[] { "A", "B", "Inner", "C" }, box.Children.Select(child => child.NameText).ToArray());
        Assert.IsEmpty(inner.Children);
        Assert.IsTrue(box.Children[3].BoolValue);
        AssertValid(sut);
    }

    [TestMethod]
    public void Outdent_OfAnObject_MovesItWithItsMembers()
    {
        MainWindowViewModel sut = Open();
        byte[] before = At(sut, Box, 2).Holder.Element.ToBytes();
        sut.SelectedSerializerNode = At(sut, Box, 2);

        sut.SerializerOutdentCommand.Execute(null);

        SerializerNodeViewModel moved = At(sut, Box + 1);
        Assert.AreEqual("Inner", moved.NameText);
        Assert.AreEqual("C", moved.Children.Single().NameText);
        CollectionAssert.AreEqual(before, moved.Holder.Element.ToBytes(), "the name stays, so the holder is the same");
        Assert.HasCount(2, At(sut, Box).Children);
        AssertValid(sut);
    }

    [TestMethod]
    public void Outdent_OfAnElement_IntoAnObject_GivesItAName_AndANewOneWhenItIsTaken()
    {
        MainWindowViewModel sut = Open();

        sut.SelectedSerializerNode = At(sut, Numbers, 1);
        sut.SerializerOutdentCommand.Execute(null);
        Assert.AreEqual("name", At(sut, Numbers + 1).NameText);
        Assert.AreEqual("2", At(sut, Numbers + 1).ValueText);

        sut.SelectedSerializerNode = At(sut, Numbers, 0);
        sut.SerializerOutdentCommand.Execute(null);
        Assert.AreEqual("name2", At(sut, Numbers + 1).NameText);
        Assert.AreEqual("1", At(sut, Numbers + 1).ValueText);
        Assert.IsEmpty(At(sut, Numbers).Children);
        AssertValid(sut);
    }

    [TestMethod]
    public void Outdent_OfAnElement_IntoAnArray_KeepsItAnElement()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel grid = At(sut, Grid);
        sut.SelectedSerializerNode = grid.Children[1].Children[0];

        sut.SerializerOutdentCommand.Execute(null);

        Assert.HasCount(3, grid.Children);
        Assert.AreEqual("2", grid.Children[2].ValueText);
        Assert.IsFalse(grid.Children[2].IsMember);
        Assert.AreEqual("[2]", grid.Children[2].Label);
        AssertValid(sut);
    }

    [TestMethod]
    public void Outdent_OfAMemberWhoseNameIsTaken_GivesItANewName()
    {
        MainWindowViewModel sut = Open();
        Rename(At(sut, Last), "c");
        sut.SelectedSerializerNode = At(sut, Box, 2, 0);

        // C goes into Box first, then into the root, where "c" is taken
        sut.SerializerOutdentCommand.Execute(null);
        sut.SerializerOutdentCommand.Execute(null);

        Assert.AreEqual("C2", At(sut, Box + 1).NameText);
        AssertValid(sut);
    }

    // ---------------------------------------------------------------- what moves with the value

    [TestMethod]
    public void TheComment_AndTheValue_MoveWithIt()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel last = At(sut, Last);
        last.CommentText = "the last one";
        last.CommitComment();
        sut.SelectedSerializerNode = At(sut, Last);

        sut.SerializerIndentCommand.Execute(null);
        SerializerNodeViewModel inGrid = At(sut, Grid).Children[^1];
        Assert.AreEqual("the last one", inGrid.CommentText);
        Assert.AreEqual("9", inGrid.ValueText);
        Assert.AreEqual("INT32", inGrid.SelectedType.Name);

        sut.SerializerOutdentCommand.Execute(null);
        SerializerNodeViewModel back = At(sut, Last);
        Assert.AreEqual("the last one", back.CommentText);
        Assert.AreEqual("9", back.ValueText);
        AssertValid(sut);
    }

    [TestMethod]
    public void IndentThenOutdent_OfAMember_GivesTheTreeBack()
    {
        MainWindowViewModel sut = Open();
        byte[] before = sut.Root.Element.ToBytes();

        sut.SelectedSerializerNode = At(sut, Numbers);
        sut.SerializerIndentCommand.Execute(null);
        sut.SerializerOutdentCommand.Execute(null);

        CollectionAssert.AreEqual(before, sut.Root.Element.ToBytes());
    }

    // ---------------------------------------------------------------- the editor follows

    [TestMethod]
    public void AMove_SelectsTheMovedValue_InBothViews_AndMarksTheFileModified()
    {
        MainWindowViewModel sut = Open();
        SerializerNodeViewModel box = At(sut, Box);
        sut.SelectedSerializerNode = At(sut, Numbers);
        NodeViewModel holder = At(sut, Numbers).Holder;
        Assert.IsFalse(sut.IsModified);

        sut.SerializerIndentCommand.Execute(null);

        Assert.AreSame(box.Children[^1], sut.SelectedSerializerNode);
        Assert.AreSame(holder, sut.SelectedNode, "the raw tree selects the moved holder");
        Assert.AreSame(box.Holder, holder.Parent);
        Assert.IsTrue(sut.IsModified);
        StringAssert.Contains(sut.StatusText, "Moved to");
        Assert.IsFalse(sut.IsStatusError);
    }

    [TestMethod]
    public void AMove_IsShownInTheYaml()
    {
        MainWindowViewModel sut = Open();
        sut.SelectedViewIndex = MainWindowViewModel.SerializerView;
        sut.SelectedSerializerNode = At(sut, Box, 2);

        sut.SerializerOutdentCommand.Execute(null);

        StringAssert.Contains(sut.SerializerText, "\nInner:");
    }

    [TestMethod]
    public void EveryValue_CanBeMovedInAndOut_AndTheTreeStaysSerializable()
    {
        MainWindowViewModel sut = Open();

        // Every value that can go in goes in and out again; the tree stays valid after every step
        foreach (int index in new[] { Numbers, Empty, NoItems, Grid, Last })
        {
            sut.SelectedSerializerNode = At(sut, index);
            Assert.IsTrue(sut.SerializerIndentCommand.CanExecute(null), $"{index}");
            sut.SerializerIndentCommand.Execute(null);
            AssertValid(sut);

            Assert.IsTrue(sut.SerializerOutdentCommand.CanExecute(null), $"{index}");
            sut.SerializerOutdentCommand.Execute(null);
            AssertValid(sut);
            Assert.AreSame(At(sut, index), sut.SelectedSerializerNode, $"{index} is back at its place");
        }
    }

    // ---------------------------------------------------------------- helpers

    private static SerializerNodeViewModel At(MainWindowViewModel sut, params int[] path)
    {
        SerializerNodeViewModel node = sut.SerializerRoots[0];

        foreach (int index in path)
        {
            node = node.Children[index];
        }

        return node;
    }

    private static void Rename(SerializerNodeViewModel node, string name)
    {
        node.NameText = name;
        node.CommitName();
    }

    private static void AssertValid(MainWindowViewModel sut)
    {
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element), "the tree follows the serializer format");
        Assert.IsTrue(sut.IsSerializable);
        Assert.IsTrue(sut.IsSerializerPanelShown);
    }

    private MainWindowViewModel Open()
    {
        Element tree = PromptuariumSerializer.ToElement(new Doc());
        files.LoadAsync("/data/tree.prmt").Returns(_ => Element.FromBytes(tree.ToBytes()));
        IMessageDialogService messages = Substitute.For<IMessageDialogService>();
        var sut = new MainWindowViewModel(files, new ChunkAnalyzer(), new NodeClipboard(), fileDialogs, messages, Substitute.For<IEditorWindowService>(), factory, formMemory, settings);
        Assert.IsTrue(sut.OpenFileAsync("/data/tree.prmt").GetAwaiter().GetResult());
        return sut;
    }
}
