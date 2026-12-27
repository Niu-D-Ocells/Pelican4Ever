using Pelican4Ever.Core.Chat;
using Xunit;
using static Pelican4Ever.Core.Chat.ChatInputLengthLogic;

namespace Pelican4Ever.Tests;

public class ChatInputLengthLogicTests
{
    private const int CharWidth = 10;
    private const int Available = 200;
    private const int BoxWidth = Available + ReservedWidth;

    private static float Measure(string text) => text.Length * CharWidth;

    private static Segment Text(string text) => new(text, Measure(text));

    private static readonly Segment Emoji = new(null, 40);

    [Fact]
    public void Limit_IsAboutTripleTheOriginal() => Assert.Equal(3, LengthMultiplier);

    [Theory]
    [InlineData(0, false)]
    [InlineData(Available, false)]
    [InlineData(Available + 1, true)]
    public void Overflows_OnlyWhenTheTextDoesNotFit(float width, bool expected)
    {
        Assert.Equal(expected, Overflows(width, BoxWidth));
    }

    [Fact]
    public void Tail_IsEverythingWhenItFits()
    {
        Assert.Equal(new TailStart(0, 0), FindVisibleTail(new[] { Text("hola"), Emoji, Text("vecinos") }, BoxWidth, Measure));
        Assert.Equal(new TailStart(0, 0), FindVisibleTail(Array.Empty<Segment>(), BoxWidth, Measure));
    }

    [Theory]
    [InlineData(21, 1)]
    [InlineData(60, 40)]
    public void Tail_KeepsTheLongestEndingOfASingleText(int length, int firstVisible)
    {
        Assert.Equal(new TailStart(0, firstVisible), FindVisibleTail(new[] { Text(new string('a', length)) }, BoxWidth, Measure));
    }

    [Fact]
    public void Tail_CutsTheTextBeforeAnEmoji()
    {
        // 200 px: el emoji (40) y «fin» (30) dejan 130 px, 13 letras de las 30 primeras.
        Assert.Equal(new TailStart(0, 17), FindVisibleTail(new[] { Text(new string('a', 30)), Emoji, Text("fin") }, BoxWidth, Measure));
    }

    [Fact]
    public void Tail_NeverCutsAnEmojiInHalf()
    {
        // Tras «a»×18 quedan 20 px y el emoji mide 40: se deja fuera entero.
        Assert.Equal(new TailStart(1, 0), FindVisibleTail(new[] { Emoji, Text(new string('a', 18)) }, BoxWidth, Measure));
    }

    [Fact]
    public void Tail_NeverStartsInTheMiddleOfASurrogatePair()
    {
        // 11 pares (22 unidades): caben 20 unidades justas; con una letra delante el corte caería a mitad de un par.
        string text = string.Concat(Enumerable.Repeat("😀", 11)) + "a";
        TailStart start = FindVisibleTail(new[] { Text(text) }, BoxWidth, Measure);

        Assert.False(char.IsLowSurrogate(text[start.Character]));
        Assert.Equal(4, start.Character);
    }
}
