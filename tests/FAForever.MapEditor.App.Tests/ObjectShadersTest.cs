using FAForever.MapEditor.App.Rendering.Gpu;

namespace FAForever.MapEditor.App.Tests
{
    /// <summary>
    /// The model program's source, which only a graphics card compiles: what the tests can check without one is
    /// that both dialects get a program that reads the uniforms the renderer sets and that the fallback is a
    /// program of its own.
    /// </summary>
    [TestClass]
    public sealed class ObjectShadersTest
    {
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void TheModelProgramShadesByTheShaderTheLevelNames(bool es)
        {
            string fragment = ObjectShaders.ModelFragment(es);

            foreach (string uniform in new[] { "uShader", "uNormals", "uSpecular", "uEnvironment", "uArmyColours", "uEye" })
            {
                Assert.IsTrue(fragment.Contains(uniform), uniform);
            }
            foreach (string formula in new[] { "shadeUef", "shadeAeon", "shadeCybran", "shadeSeraphim", "pbr(", "environmentBrdf" })
            {
                Assert.IsTrue(fragment.Contains(formula), formula);
            }
            Assert.IsFalse(fragment.Contains("uShading"));
        }

        [TestMethod]
        public void TheFallbackProgramIsTheLookWithoutTheGameShading()
        {
            string fallback = ObjectShaders.ModelFragmentFallback(true);

            Assert.AreNotEqual(ObjectShaders.ModelFragment(true), fallback);
            Assert.IsFalse(fallback.Contains("shadeUef"));
            Assert.IsTrue(fallback.Contains("lightOf(normal)"));
        }
    }
}
