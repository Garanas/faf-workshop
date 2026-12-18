namespace FAForever.Inspect.Tests
{
    [TestClass]
    public class ModelPathTest
    {
        [TestMethod]
        [DataRow("skybox.planets[0].texture", "skybox.planets[0].texture")]
        [DataRow("Markers['Mass 139'].position", "Markers['Mass 139'].position")]
        [DataRow("Weapon[1]", "Weapon[1]")]
        [DataRow("userInput[2..5]", "userInput[2..5]")]
        [DataRow("userInput[10..]", "userInput[10..]")]
        [DataRow("userInput[type=IssueCommand][*]", "userInput[type=IssueCommand][*]")]
        [DataRow("", "")]
        public void ReadsAndWritesPaths(string text, string expected)
        {
            Assert.AreEqual(expected, ModelPath.Parse(text).ToString());
        }

        [TestMethod]
        [DataRow("[0..")]
        [DataRow("a['b]")]
        public void RefusesAnUnclosedBracket(string text)
        {
            Assert.ThrowsException<FormatException>(() => ModelPath.Parse(text));
        }
    }
}
