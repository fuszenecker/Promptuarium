using NSubstitute;
using PStudio.Interfaces;
using PStudio.Models;
using PStudio.Presentation;
using PStudio.Services;
using PStudio.ViewModels;
using Promptuarium;
using Promptuarium.Serializer;

namespace PStudio.Tests.ViewModels;

/// <summary>The serializer view of the editor: shown for a serializable tree, edited in place, following the raw tree.</summary>
[TestClass]
public sealed class SerializerViewTests
{
    private readonly ITreeFileService files = Substitute.For<ITreeFileService>();
    private readonly IFileDialogService fileDialogs = Substitute.For<IFileDialogService>();
    private readonly IViewModelFactory factory = Substitute.For<IViewModelFactory>();
    private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();
    private readonly IFormMemory formMemory = Substitute.For<IFormMemory>();

    public SerializerViewTests()
    {
        factory.CreateContentEditor(Arg.Any<string>()).Returns(call => new ContentEditorViewModel(call.Arg<string>(), fileDialogs, files));
        settings.Settings.Returns(new StudioSettings());
        formMemory.Recall(Arg.Any<string>()).Returns(_ => new FileForms());
    }

    public sealed class Sample
    {
        public string Name { get; set; } = "demo";

        public int Count { get; set; } = 3;

        public bool Enabled { get; set; } = true;

        public List<string> Tags { get; set; } = ["a", "b"];

        public Inner Inner { get; set; } = new();
    }

    public sealed class Inner
    {
        public double Rate { get; set; } = 1.5;
    }

    [TestMethod]
    public void SerializableTree_IsShown_WhateverItsSignature()
    {
        Element tree = PromptuariumSerializer.ToElement(new Sample());
        tree.MetaData = Data.FromAsciiString("MYAPP1");

        MainWindowViewModel sut = Open(tree);

        Assert.IsTrue(sut.IsSerializable);
        Assert.IsTrue(sut.IsSerializerPanelShown);
        SerializerNodeViewModel root = sut.SerializerRoots.Single();
        CollectionAssert.AreEqual(new[] { "Name", "Count", "Enabled", "Tags", "Inner" }, root.Children.Select(child => child.NameText).ToArray());
        Assert.AreEqual("demo", root.Children[0].ValueText);
        Assert.AreEqual("INT32", root.Children[1].SelectedType.Name);
        Assert.AreEqual("3", root.Children[1].ValueText);
        Assert.IsTrue(root.Children[2].BoolValue);
        Assert.AreEqual("[1]", root.Children[3].Children[1].Label);
        Assert.AreEqual("1.5", root.Children[4].Children[0].ValueText);
    }

    [TestMethod]
    public void NewTree_IsAnEmptyObject()
    {
        MainWindowViewModel sut = Create();

        Assert.IsTrue(sut.IsSerializerPanelShown);
        Assert.AreSame(sut.Root, sut.SelectedSerializerNode!.Holder);
    }

    [TestMethod]
    public void TreeThatIsNotSerializable_IsNotShown_AndTheViewClosesWhenItBreaks()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));

        // A raw child of the root without a tag
        sut.SelectedNode = sut.Root;
        sut.AddChildCommand.Execute(null);

        Assert.IsFalse(sut.IsSerializable);
        Assert.IsFalse(sut.IsSerializerPanelShown);
        Assert.IsEmpty(sut.SerializerRoots);
        Assert.IsFalse(sut.IsStatusError, "not every tree is serializable: it is no error");
        StringAssert.Contains(sut.StatusText, "no serializer view");

        sut.DeleteCommand.Execute(null);

        Assert.IsTrue(sut.IsSerializerPanelShown);
    }

    [TestMethod]
    public void View_CanBeSwitchedOff_AndTheChoiceIsKept()
    {
        MainWindowViewModel sut = Create();

        sut.ToggleSerializerPanelCommand.Execute(null);

        Assert.IsFalse(sut.IsSerializerPanelShown);
        Assert.IsFalse(settings.Settings.View.IsSerializerPanelVisible);
        settings.Received().Save();
    }

    [TestMethod]
    public void TextBesideTheView_CanBeHidden_AndTheChoiceIsKept()
    {
        MainWindowViewModel sut = Create();
        Assert.IsTrue(sut.IsTextPanelShown);
        Assert.IsTrue(sut.IsSidePanelShown);

        sut.ToggleTextPanelCommand.Execute(null);

        Assert.IsFalse(sut.IsTextPanelShown);
        Assert.IsFalse(sut.IsSidePanelShown);
        Assert.IsTrue(sut.IsSerializerPanelShown);
        Assert.IsFalse(settings.Settings.View.IsTextPanelVisible);
        settings.Received().Save();

        // The raw tree keeps its editors beside it
        sut.SelectedViewIndex = MainWindowViewModel.RawView;
        Assert.IsTrue(sut.IsSidePanelShown);
        Assert.IsFalse(sut.IsTextPanelShown);

        // Shown again, the text is made at once
        sut.SelectedViewIndex = MainWindowViewModel.SerializerView;
        sut.ToggleTextPanelCommand.Execute(null);
        Assert.IsTrue(sut.IsTextPanelShown);
        Assert.IsFalse(string.IsNullOrEmpty(sut.SerializerText));
    }

    [TestMethod]
    public void HiddenText_IsRememberedFromTheSettings()
    {
        settings.Settings.View.IsTextPanelVisible = false;

        MainWindowViewModel sut = Create();

        Assert.IsFalse(sut.IsTextPanelVisible);
        Assert.IsFalse(sut.IsSidePanelShown);
    }

    [TestMethod]
    public void HiddenText_IsNotMade_AndShownAgainItHasTheEdits()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        StringAssert.Contains(sut.SerializerText, "Count: 3");
        sut.ToggleTextPanelCommand.Execute(null);

        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];
        count.ValueText = "42";
        Assert.IsTrue(count.CommitValue());
        sut.IsJsonShown = true;

        // Hidden, the text is left as it was (it is not made for nothing)
        StringAssert.Contains(sut.SerializerText, "Count: 3");

        sut.ToggleTextPanelCommand.Execute(null);
        StringAssert.Contains(sut.SerializerText, "\"Count\": 42");
    }

    [TestMethod]
    public void TextPanel_CanBeSwitchedOnTheRawTreeToo()
    {
        MainWindowViewModel sut = Create();
        sut.SelectedViewIndex = MainWindowViewModel.RawView;

        sut.ToggleTextPanelCommand.Execute(null);

        // Nothing changes on the raw tree, but the choice is kept for the serializer view
        Assert.IsTrue(sut.IsSidePanelShown);
        Assert.IsFalse(settings.Settings.View.IsTextPanelVisible);
        sut.SelectedViewIndex = MainWindowViewModel.SerializerView;
        Assert.IsFalse(sut.IsTextPanelShown);
        Assert.IsFalse(sut.IsSidePanelShown);
    }

    [TestMethod]
    public void HiddenSerializerView_ShowsTheEditors_WhateverTheText()
    {
        MainWindowViewModel sut = Create();
        sut.ToggleTextPanelCommand.Execute(null);
        Assert.IsFalse(sut.IsSidePanelShown);

        sut.ToggleSerializerPanelCommand.Execute(null);

        Assert.AreEqual(MainWindowViewModel.RawView, sut.SelectedViewIndex);
        Assert.IsTrue(sut.IsSidePanelShown);
        Assert.IsFalse(sut.IsTextPanelShown);
    }

    [TestMethod]
    public void ChangesOfTheTextPanel_AreNotified()
    {
        MainWindowViewModel sut = Create();
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        sut.ToggleTextPanelCommand.Execute(null);
        CollectionAssert.IsSubsetOf(new[] { nameof(sut.IsTextPanelVisible), nameof(sut.IsTextPanelShown), nameof(sut.IsSidePanelShown) }, changed);

        changed.Clear();
        sut.SelectedViewIndex = MainWindowViewModel.RawView;
        CollectionAssert.IsSubsetOf(new[] { nameof(sut.IsTextPanelShown), nameof(sut.IsSidePanelShown) }, changed);
    }

    [TestMethod]
    public void TabOfTheSerializerView_ComesToTheFront_AndGoesAwayWithIt()
    {
        MainWindowViewModel sut = Create();

        // A serializable tree is opened in the serializer view
        Assert.AreEqual(MainWindowViewModel.SerializerView, sut.SelectedViewIndex);

        sut.ToggleSerializerPanelCommand.Execute(null);
        Assert.AreEqual(MainWindowViewModel.RawView, sut.SelectedViewIndex);

        sut.ToggleSerializerPanelCommand.Execute(null);
        Assert.AreEqual(MainWindowViewModel.SerializerView, sut.SelectedViewIndex);

        // A tree that is not serializable any more shows the raw tree
        sut.AddChildCommand.Execute(null);
        Assert.AreEqual(MainWindowViewModel.RawView, sut.SelectedViewIndex);
    }

    [TestMethod]
    public void Selections_FollowEachOther()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel rate = sut.SerializerRoots[0].Children[4].Children[0];

        sut.SelectedSerializerNode = rate;

        Assert.AreSame(rate.Holder, sut.SelectedNode);
        Assert.IsTrue(rate.Holder.Parent!.IsExpanded);

        // The VALUE node of a holder selects the holder in the serializer view, and stays selected in the raw tree
        NodeViewModel countValue = sut.Root.Children[1].Children[1];
        sut.SelectedNode = countValue;

        Assert.AreSame(sut.SerializerRoots[0].Children[1], sut.SelectedSerializerNode);
        Assert.AreSame(countValue, sut.SelectedNode);
    }

    [TestMethod]
    public void EditedValue_IsTypeChecked_AndStoredInTheRawTree()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];

        count.ValueText = "12x";
        Assert.IsFalse(count.CommitValue());
        Assert.IsTrue(count.HasValueError);
        Assert.IsFalse(sut.IsModified);

        count.ValueText = "-7";
        Assert.IsTrue(count.CommitValue());

        Assert.AreEqual(-7, sut.Root.Element[1][1].Data.AsInt());
        Assert.IsTrue(sut.IsModified);
        Assert.AreSame(count, sut.SerializerRoots[0].Children[1]);
    }

    [TestMethod]
    public void RawEdit_IsShownInTheSerializerView()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        sut.SelectedNode = sut.Root.Children[0];

        sut.Data.Text = "renamed";
        sut.Data.ApplyPending();

        Assert.AreEqual("renamed", sut.SerializerRoots[0].Children[0].NameText);
    }

    [TestMethod]
    public void Rename_And_Comment_ChangeTheRawTree()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel name = sut.SerializerRoots[0].Children[0];

        name.NameText = "Title";
        name.CommitName();
        name.CommentText = "the title";
        name.CommitComment();

        Element holder = sut.Root.Element[0];
        Assert.AreEqual("Title", holder.Data.AsUtf8String());
        Assert.AreEqual("the title", holder[1].Data.AsUtf8String());
        Assert.AreEqual("the title", name.CommentTip);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
    }

    [TestMethod]
    public void TypeChange_ConvertsTheValue()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];

        count.SelectedType = SerializerEditing.TypeOf(0x43);
        Assert.AreEqual("INT64", count.SelectedType.Name);
        Assert.AreEqual("3", count.ValueText);
        Assert.HasCount(8, sut.Root.Element[1][1].Data.ToArray());

        count.SelectedType = SerializerEditing.TypeOf(0xD0);
        Assert.AreEqual("1970-01-01", count.ValueText);

        count.SelectedType = SerializerEditing.TypeOf(0x20);
        Assert.IsTrue(count.IsStructure);
        Assert.HasCount(1, sut.Root.Element[1].Children);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
    }

    [TestMethod]
    public void ArrayBecomesAnObject_OfItsElements_ButNotAScalar()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel tags = sut.SerializerRoots[0].Children[3];

        tags.SelectedType = SerializerEditing.TypeOf(0x80);
        Assert.AreEqual("ARRAY", tags.SelectedType.Name);
        Assert.IsTrue(sut.IsStatusError);

        tags.SelectedType = SerializerEditing.TypeOf(0x20);
        CollectionAssert.AreEqual(new[] { "0", "1" }, tags.Children.Select(child => child.NameText).ToArray());
        Assert.AreEqual("b", tags.Children[1].ValueText);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
    }

    [TestMethod]
    public void Add_Delete_Move_KeepTheTreeSerializable()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerEditRequestedProbe probe = new(sut);
        SerializerNodeViewModel root = sut.SerializerRoots[0];

        sut.SelectedSerializerNode = root;
        sut.SerializerAddCommand.Execute(null);
        // "Name" is taken already: the names are matched regardless of case when read
        Assert.AreEqual("name2", root.Children[^1].NameText);
        Assert.AreSame(root.Children[^1], sut.SelectedSerializerNode);
        Assert.AreSame(root.Children[^1], probe.Last);

        sut.SerializerAddAfterCommand.Execute(null);
        Assert.AreEqual("name3", root.Children[^1].NameText);

        sut.SelectedSerializerNode = root.Children[3];
        sut.SerializerAddCommand.Execute(null);
        Assert.AreEqual("[2]", root.Children[3].Children[2].Label);

        sut.SerializerMoveUpCommand.Execute(null);
        Assert.AreEqual("", root.Children[3].Children[1].ValueText);
        Assert.AreSame(root.Children[3].Children[1], sut.SelectedSerializerNode);

        sut.SerializerDeleteCommand.Execute(null);
        Assert.HasCount(2, root.Children[3].Children);

        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
        Assert.IsTrue(sut.IsSerializerPanelShown);
    }

    [TestMethod]
    public void IndentAndOutdent_MoveAValueIntoTheObjectOrArrayBeforeIt_AndOutOfIt()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel root = sut.SerializerRoots[0];

        // Only into an object or an array before it, only out of a value that is not a member of the root
        sut.SelectedSerializerNode = root.Children[2];
        Assert.IsFalse(sut.SerializerIndentCommand.CanExecute(null), "Count before Enabled is no object nor array");
        Assert.IsFalse(sut.SerializerOutdentCommand.CanExecute(null), "a member of the root can not go out");
        sut.SelectedSerializerNode = root;
        Assert.IsFalse(sut.SerializerIndentCommand.CanExecute(null));
        Assert.IsFalse(sut.SerializerOutdentCommand.CanExecute(null));

        // A member out of its object keeps its name, and goes back into it with it
        SerializerNodeViewModel inner = root.Children[4];
        sut.SelectedSerializerNode = inner.Children[0];
        Assert.IsTrue(sut.SerializerOutdentCommand.CanExecute(null));
        sut.SerializerOutdentCommand.Execute(null);

        Assert.HasCount(6, root.Children);
        Assert.IsEmpty(inner.Children);
        Assert.AreEqual("Rate", root.Children[5].NameText);
        Assert.AreEqual("1.5", root.Children[5].ValueText);
        Assert.AreSame(root.Children[5], sut.SelectedSerializerNode);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));

        sut.SerializerIndentCommand.Execute(null);
        Assert.HasCount(5, root.Children);
        Assert.AreEqual("Rate", inner.Children.Single().NameText);
        Assert.AreSame(inner.Children[0], sut.SelectedSerializerNode);
        Assert.IsTrue(inner.IsExpanded);

        // Into an array a value is an element, without its name; out of it into an object it gets a new name
        sut.SelectedSerializerNode = inner;
        sut.SerializerIndentCommand.Execute(null);
        SerializerNodeViewModel tags = root.Children[3];
        Assert.HasCount(3, tags.Children);
        Assert.IsFalse(tags.Children[2].IsMember);
        Assert.AreEqual("[2]", tags.Children[2].Label);
        Assert.AreEqual("Rate", tags.Children[2].Children.Single().NameText);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));

        sut.SerializerOutdentCommand.Execute(null);
        Assert.HasCount(2, tags.Children);
        Assert.AreEqual("name2", root.Children[4].NameText, "\"name\" is taken: the names are matched regardless of case");
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
        Assert.IsTrue(sut.IsSerializerPanelShown);
    }

    [TestMethod]
    public void Outdent_OfAMemberWhoseNameIsTaken_GivesItANewName()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel root = sut.SerializerRoots[0];
        SerializerNodeViewModel inner = root.Children[4];
        sut.SelectedSerializerNode = root.Children[1];
        sut.SerializerAddAfterCommand.Execute(null);
        root.Children[2].NameText = "rate";
        root.Children[2].CommitName();

        sut.SelectedSerializerNode = inner.Children[0];
        sut.SerializerOutdentCommand.Execute(null);

        Assert.AreEqual("Rate2", root.Children[^1].NameText);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
    }

    [TestMethod]
    public void Rows_AreTexts_UntilEdited()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];
        SerializerNodeViewModel enabled = sut.SerializerRoots[0].Children[2];

        Assert.IsTrue(count.IsNameShown && count.IsTypeShown && count.IsValueShown);
        Assert.IsFalse(count.IsNameEdited || count.IsTypeEdited || count.IsTextValueEdited);
        Assert.AreEqual("3", count.ValueDisplay);
        Assert.AreEqual("true", enabled.ValueDisplay);
        Assert.IsFalse(enabled.IsBoolEdited);

        count.IsEditing = true;
        enabled.IsEditing = true;

        Assert.IsTrue(count.IsNameEdited && count.IsTypeEdited && count.IsTextValueEdited);
        Assert.IsFalse(count.IsNameShown || count.IsTypeShown || count.IsValueShown);
        Assert.IsTrue(enabled.IsBoolEdited);
    }

    [TestMethod]
    public void CommitEdit_AppliesTheName_TheValue_AndTheComment_Together()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];

        count.IsEditing = true;
        count.NameText = "Total";
        count.ValueText = "42";
        count.CommentText = "the total";

        Assert.IsTrue(count.CommitEdit());

        Element holder = sut.Root.Element[1];
        Assert.AreEqual("Total", holder.Data.AsUtf8String());
        Assert.AreEqual("the total", holder[1].Data.AsUtf8String());
        Assert.AreEqual(42, holder.Children.Single(child => child.MetaData.Span[0] == 0x03).Data.AsInt());
        Assert.IsFalse(count.IsEditing);
        Assert.AreEqual("the total", count.CommentTip);
        Assert.AreSame(count, sut.SerializerRoots[0].Children[1]);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
    }

    [TestMethod]
    public void CommitEdit_WithAnInvalidValue_ChangesNothing_AndTheRowStaysEdited()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];
        byte[] before = sut.Root.Element.ToBytes();

        count.IsEditing = true;
        count.NameText = "Total";
        count.ValueText = "forty";

        Assert.IsFalse(count.CommitEdit());
        Assert.IsTrue(count.IsEditing);
        Assert.IsTrue(count.HasValueError);
        CollectionAssert.AreEqual(before, sut.Root.Element.ToBytes());
        Assert.IsTrue(sut.IsStatusError);
    }

    [TestMethod]
    public void CancelEdit_DropsTheEdits()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel count = sut.SerializerRoots[0].Children[1];
        byte[] before = sut.Root.Element.ToBytes();

        count.IsEditing = true;
        count.NameText = "Total";
        count.ValueText = "42";
        count.CommentText = "x";
        count.CancelEdit();

        Assert.IsFalse(count.IsEditing);
        Assert.AreEqual("Count", count.NameText);
        Assert.AreEqual("3", count.ValueText);
        Assert.AreEqual(string.Empty, count.CommentText);
        CollectionAssert.AreEqual(before, sut.Root.Element.ToBytes());
        Assert.IsFalse(sut.IsModified);
    }

    [TestMethod]
    public void RootComment_IsEditedWithTheRoot_AndAnEmptyCommentIsRemoved()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel root = sut.SerializerRoots[0];

        root.IsEditing = true;
        root.CommentText = "the file";
        Assert.IsTrue(root.CommitEdit());
        Assert.AreEqual("the file", sut.Root.Element[0].Data.AsUtf8String());

        root.IsEditing = true;
        root.CommentText = string.Empty;
        Assert.IsTrue(root.CommitEdit());
        Assert.IsFalse(root.HasComment);
        Assert.IsTrue(PromptuariumSerializer.IsValid(sut.Root.Element));
    }

    [TestMethod]
    public void NewMember_IsEdited()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        sut.SelectedSerializerNode = sut.SerializerRoots[0];

        sut.SerializerAddCommand.Execute(null);

        Assert.IsTrue(sut.SelectedSerializerNode!.IsEditing);
    }

    [TestMethod]
    public void NameColumn_IsNarrowerByTheIndentation()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel tags = sut.SerializerRoots[0].Children[3];

        double member = tags.NameWidth.Value;
        double item = tags.Children[0].NameWidth.Value;

        Assert.AreEqual(SerializerNodeViewModel.Indent, member - item, 0.001);
    }

    [TestMethod]
    public void BoolValue_IsStored()
    {
        MainWindowViewModel sut = Open(PromptuariumSerializer.ToElement(new Sample()));
        SerializerNodeViewModel enabled = sut.SerializerRoots[0].Children[2];

        enabled.BoolValue = false;

        Assert.AreEqual(0, sut.Root.Element[2][1].Data.Span[0]);
        Assert.IsFalse(enabled.BoolValue);
    }

    private sealed class SerializerEditRequestedProbe
    {
        public SerializerEditRequestedProbe(MainWindowViewModel sut) => sut.SerializerEditRequested += node => Last = node;

        public SerializerNodeViewModel? Last { get; private set; }
    }

    private MainWindowViewModel Create()
    {
        IMessageDialogService messages = Substitute.For<IMessageDialogService>();
        return new MainWindowViewModel(files, new ChunkAnalyzer(), new NodeClipboard(), fileDialogs, messages, Substitute.For<IEditorWindowService>(), factory, formMemory, settings);
    }

    private MainWindowViewModel Open(Element tree)
    {
        files.LoadAsync("/data/tree.prmt").Returns(_ => Element.FromBytes(tree.ToBytes()));
        MainWindowViewModel sut = Create();
        Assert.IsTrue(sut.OpenFileAsync("/data/tree.prmt").GetAwaiter().GetResult());
        return sut;
    }
}
