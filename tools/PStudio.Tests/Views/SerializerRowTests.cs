using Avalonia.Input;
using PStudio.Views;

namespace PStudio.Tests.Views;

/// <summary>The keys that stop in an edited row of the serializer view, and the ones that go on to the window.</summary>
[TestClass]
public sealed class SerializerRowTests
{
    [TestMethod]
    [DataRow(Key.Up)]
    [DataRow(Key.Down)]
    [DataRow(Key.Left)]
    [DataRow(Key.Right)]
    [DataRow(Key.Home)]
    [DataRow(Key.End)]
    [DataRow(Key.PageUp)]
    [DataRow(Key.PageDown)]
    [DataRow(Key.Insert)]
    [DataRow(Key.Delete)]
    public void KeysThatTypeNoText_StopInTheRow(Key key)
    {
        Assert.IsTrue(SerializerRow.StopsHere(new KeyEventArgs { Key = key }));
        Assert.IsTrue(SerializerRow.StopsHere(new KeyEventArgs { Key = key, KeyModifiers = KeyModifiers.Shift }));
    }

    // A handled key types nothing: these go on to the box (the tree of the row leaves them alone)
    [TestMethod]
    [DataRow(Key.A, "a")]
    [DataRow(Key.D5, "5")]
    [DataRow(Key.Space, " ")]
    [DataRow(Key.OemMinus, "-")]
    [DataRow(Key.Add, "+")]
    [DataRow(Key.Subtract, "-")]
    [DataRow(Key.Multiply, "*")]
    [DataRow(Key.OemPeriod, ".")]
    [DataRow(Key.None, "ő")]
    public void KeysThatTypeAText_GoOnToTheBox(Key key, string symbol)
    {
        Assert.IsFalse(SerializerRow.StopsHere(new KeyEventArgs { Key = key, KeySymbol = symbol }));
        Assert.IsFalse(SerializerRow.StopsHere(new KeyEventArgs { Key = key, KeySymbol = symbol.ToUpperInvariant(), KeyModifiers = KeyModifiers.Shift }));

        // Without a symbol, by the key
        if (key != Key.None)
        {
            Assert.IsFalse(SerializerRow.StopsHere(new KeyEventArgs { Key = key }));
        }
    }

    [TestMethod]
    [DataRow(Key.S, KeyModifiers.Control)]
    [DataRow(Key.S, KeyModifiers.Control | KeyModifiers.Shift)]
    [DataRow(Key.O, KeyModifiers.Control)]
    [DataRow(Key.Up, KeyModifiers.Alt)]
    [DataRow(Key.Down, KeyModifiers.Meta)]
    [DataRow(Key.F1, KeyModifiers.None)]
    [DataRow(Key.F6, KeyModifiers.None)]
    [DataRow(Key.F7, KeyModifiers.None)]
    [DataRow(Key.F8, KeyModifiers.None)]
    [DataRow(Key.F24, KeyModifiers.Shift)]
    public void KeysWithCtrlOrAlt_AndTheFunctionKeys_GoOn(Key key, KeyModifiers modifiers)
    {
        Assert.IsFalse(SerializerRow.StopsHere(new KeyEventArgs { Key = key, KeyModifiers = modifiers }));
    }
}
