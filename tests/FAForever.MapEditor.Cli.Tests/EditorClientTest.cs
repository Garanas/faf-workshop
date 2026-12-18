using System.Text.Json.Nodes;

namespace FAForever.MapEditor.Cli.Tests
{
    [TestClass]
    public sealed class EditorClientTest
    {
        [TestMethod]
        public void FlatPairsStayAsTheyWere()
        {
            JsonObject body = EditorClient.BuildBody("run", ["id=snapshot.look", "x=3", "name=Camera"], null);

            Assert.AreEqual("snapshot.look", (string?)body["id"]);
            Assert.AreEqual(3, (int?)body["x"]);
            Assert.AreEqual("Camera", (string?)body["name"]);
        }

        [TestMethod]
        public void TheJsonObjectCarriesAnArgumentCalledIdAndArrays()
        {
            JsonObject body = EditorClient.BuildBody("run", ["snapshot.look"], "{\"id\":3,\"refs\":[\"snapshot:3\"]}");

            Assert.AreEqual("snapshot.look", (string?)body["id"], "the first bare word is the command");
            JsonObject args = body["args"]!.AsObject();
            Assert.AreEqual(3, (int?)args["id"]);
            Assert.AreEqual("snapshot:3", (string?)args["refs"]![0]);
        }

        [TestMethod]
        public void TheJsonObjectMergesWithFlatPairsOfAnotherCommand()
        {
            JsonObject body = EditorClient.BuildBody("mouse", ["x=1"], "{\"y\":2}");

            Assert.AreEqual(1, (int?)body["x"]);
            Assert.AreEqual(2, (int?)body["y"]);
            Assert.IsNull(body["args"]);
        }

        [TestMethod]
        public void TheJsonCanComeFromAFile()
        {
            string file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, "{\"id\":7}");

                JsonObject body = EditorClient.BuildBody("run", ["id=x"], "@" + file);

                Assert.AreEqual(7, (int?)body["args"]!["id"]);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [TestMethod]
        public void BadInputIsRefused()
        {
            Assert.ThrowsException<ArgumentException>(() => EditorClient.BuildBody("run", [], "[1]"));
            Assert.ThrowsException<ArgumentException>(() => EditorClient.BuildBody("run", [], "{oops"));
            Assert.ThrowsException<ArgumentException>(() => EditorClient.BuildBody("mouse", ["nonsense"], null));
        }
    }
}
