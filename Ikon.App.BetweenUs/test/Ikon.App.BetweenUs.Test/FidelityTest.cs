/// <summary>What code can prove about a translation: every number is still there, and it is about as long as the line.</summary>
public class FidelityTest
{
    // The second reading stops a line on any doubt, and a reading that could not be had is no pass
    [Fact]
    public void WhyNot_ASecondReading_PassesOnlyWhenItIsSureOfAllThree()
    {
        Assert.Null(Fidelity.WhyNot(new Reading { SameNegation = true, SameNames = true, SameNumbers = true }));
        Assert.Equal("untranslated", Fidelity.WhyNot(new Reading { SameNegation = false, SameNames = true, SameNumbers = true }));
        Assert.Equal("untranslated", Fidelity.WhyNot(new Reading { SameNegation = true, SameNames = false, SameNumbers = true }));
        Assert.Equal("numbers", Fidelity.WhyNot(new Reading { SameNegation = true, SameNames = true, SameNumbers = false }));
        Assert.NotNull(Fidelity.WhyNot(new Reading()));
        Assert.Equal("unchecked", Fidelity.WhyNot((Reading?)null));
    }

    [Theory]
    [InlineData("Take 2 tablets 3 times a day", "Tome 2 tabletas 3 veces al día")]
    [InlineData("Your appointment is at 10:30", "Tu cita es a las 10:30")]
    [InlineData("Room 4, second floor", "الغرفة ٤ في الطابق الثاني")]
    [InlineData("कमरा ४", "Room 4")]
    [InlineData("Good morning", "おはようございます")]
    [InlineData("お名前を教えてください", "Could you tell me your name, please?")]
    [InlineData("Yes", "Kyllä")]
    [InlineData("Room 4, on the 2nd floor", "الغرفة 4 في الطابق الثاني")]
    [InlineData("请您明天早上八点以前空腹来医院抽血，然后带着化验单到二楼的三号诊室找王医生。", "Please come to the hospital tomorrow morning before eight o'clock on an empty stomach to have your blood drawn, and after that take the laboratory report to consulting room number three on the second floor and ask for Doctor Wang.")]
    [InlineData("A table at 08:00", "Pöytä kello 8.00")]
    public void WhyNot_AFaithfulTranslation_Passes(string line, string translation) => Assert.Null(Fidelity.WhyNot(line, translation));

    [Theory]
    [InlineData("Take 2 tablets 3 times a day", "Tome 2 tabletas al día")]
    [InlineData("Take 2 tablets 3 times a day", "Tome 3 tabletas 3 veces al día")]
    [InlineData("Your appointment is at 10:30", "Tu cita es a las 10:00")]
    [InlineData("It costs 250 euros", "Se on 25 euroa")]
    [InlineData("Room 4, on the 2nd floor", "الغرفة في الطابق الثاني")]
    public void WhyNot_ANumberThatIsMissingOrChanged_IsRefused(string line, string translation) => Assert.Equal("numbers", Fidelity.WhyNot(line, translation));

    // "2 and 2" needs two 2s: one of them alone has lost a number
    [Fact]
    public void WhyNot_ANumberSaidTwice_MustBeThereTwice()
    {
        Assert.Equal("numbers", Fidelity.WhyNot("2 in the morning and 2 at night", "2 por la mañana y por la noche"));
        Assert.Null(Fidelity.WhyNot("2 in the morning and 2 at night", "2 por la mañana y 2 por la noche"));
    }

    [Fact]
    public void WhyNot_ATranslationThatGrewSentences_IsRefused() =>
        Assert.Equal("untranslated", Fidelity.WhyNot("Yes", "Sí, por supuesto. Además le recomiendo que descanse mucho, beba agua y vuelva mañana si no mejora, porque es importante."));

    [Fact]
    public void WhyNot_ATranslationThatLostMostOfTheLine_IsRefused() =>
        Assert.Equal("untranslated", Fidelity.WhyNot("We need to move the scaffolding before the concrete arrives tomorrow morning, and the crane has to be booked for the whole week after that, so call them today", "Sí"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void WhyNot_NoTranslation_IsRefused(string? translation) => Assert.Equal("untranslated", Fidelity.WhyNot("Hello", translation));

    [Fact]
    public void Numbers_ReadsDigitsOfAnyScript() =>
        Assert.Equal(["10", "30", "4", "25", "8", "0"], Fidelity.Numbers("10:30, ٤ and २५ at 08:00"));
}
