using Shouldly;
using Siren.Variables;

namespace Siren.Test.Services;

public class PersistentVariableTests
{
    // The database reads an empty text back as null
    [Fact(DisplayName = "A variable stored with an empty value or key is read back with one")]
    public void ToVariable_ReadsMissingTextAsEmpty()
    {
        var variable = new PersistentVariable { Key = null!, Value = null! }.ToVariable();

        variable.Key.ShouldBe("");
        variable.Value.ShouldBe("");
    }
}
