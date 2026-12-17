namespace UnityEngine.Rendering
{
    internal static class PipelineDefaultReflection
    {
        // Takes the default reflection from RenderSettings until ReturnToRenderSettings.
        public static void Publish(Texture texture, float gammaSpaceIntensity) =>
            ReflectionProbe.SetPipelineDefaultReflection(texture, gammaSpaceIntensity);

        public static void ReturnToRenderSettings() =>
            ReflectionProbe.ReturnDefaultReflectionToRenderSettings();
    }
}
