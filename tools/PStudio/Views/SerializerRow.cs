using System;
using Avalonia.Controls;
using Avalonia.Input;
using PStudio.ViewModels;

namespace PStudio.Views;

/// <summary>
/// A row of the serializer view. While it is edited, the keys that its boxes leave unhandled and that type no text (the
/// arrows, Home, End, Page Up, Page Down, Insert, Delete) stop here: they do not reach the tree, so they neither move
/// its selection nor add or delete values. A key that types a text (a letter, a digit, Space, +, -, *) is not handled
/// here, because a handled key types nothing; the tree of the row (a <see cref="SerializerTreeView"/>) leaves it alone.
/// The keys with Ctrl or Alt, and the function keys, go on (Ctrl+S, F7, F8).
/// </summary>
public sealed class SerializerRow : Grid
{
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!e.Handled && e.Source != this && DataContext is SerializerNodeViewModel { IsEditing: true } && StopsHere(e))
        {
            e.Handled = true;
        }
    }

    internal static bool StopsHere(KeyEventArgs e)
    {
        return (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0
            && e.Key is not (>= Key.F1 and <= Key.F24)
            && !TypesText(e);
    }

    /// <summary>Whether a key types a text in a box (a handled one would not): it has a symbol that is not a control character.</summary>
    internal static bool TypesText(KeyEventArgs e)
    {
        if (e.KeySymbol is { Length: > 0 } symbol)
        {
            return !char.IsControl(symbol[0]);
        }

        // Without a symbol (some platforms do not tell it): by the key
        return e.Key is Key.Space or (>= Key.D0 and <= Key.D9) or (>= Key.A and <= Key.Z) or (>= Key.NumPad0 and <= Key.Divide)
            or (>= Key.OemSemicolon and <= Key.OemBackslash) or Key.Oem102;
    }

    /// <summary>Whether a key comes from a box of an edited row (not from the item of the row): the tree leaves it alone.</summary>
    internal static bool IsFromEditedRow(KeyEventArgs e)
    {
        return e.Source is Control { DataContext: SerializerNodeViewModel { IsEditing: true } } control and not TreeViewItem;
    }
}

/// <summary>
/// The tree of the serializer view: a key typed in a box of an edited row (a letter, Space, +, -, *) does not move its
/// selection, nor expand or collapse a value; the box gets its text.
/// </summary>
public sealed class SerializerTreeView : TreeView
{
    protected override Type StyleKeyOverride => typeof(TreeView);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new SerializerTreeViewItem();

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey) => NeedsContainer<SerializerTreeViewItem>(item, out recycleKey);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!SerializerRow.IsFromEditedRow(e))
        {
            base.OnKeyDown(e);
        }
    }
}

/// <summary>An item of the <see cref="SerializerTreeView"/>, and of its items.</summary>
public sealed class SerializerTreeViewItem : TreeViewItem
{
    protected override Type StyleKeyOverride => typeof(TreeViewItem);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new SerializerTreeViewItem();

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey) => NeedsContainer<SerializerTreeViewItem>(item, out recycleKey);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!SerializerRow.IsFromEditedRow(e))
        {
            base.OnKeyDown(e);
        }
    }
}
