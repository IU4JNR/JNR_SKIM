using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SunSkim.Dsp;

namespace SunSkim;

/// <summary>Runs the DeepCW network (model by e04, MIT) with ONNX Runtime (Microsoft, MIT).</summary>
internal sealed class DeepCwOrt : IDeepCwModel
{
    private readonly InferenceSession _session;

    private DeepCwOrt(byte[] model)
    {
        var o = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1, GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        _session = new InferenceSession(model, o);
    }

    public float[] Run(float[] spec, int frames)
    {
        var t = new DenseTensor<float>(spec, new[] { 1, 1, frames, DeepCw.Bins });
        using var r = _session.Run(new[] { NamedOnnxValue.CreateFromTensor("spectrogram", t) });
        return r.First().AsTensor<float>().ToArray();
    }

    /// <summary>Loads the embedded network once; on failure DeepCw.LoadError says why and the classic decoder is used.</summary>
    private static readonly object LoadLock = new();
    public static void Load()
    {
        lock (LoadLock)
        {
        if (DeepCw.Model != null) return;
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("deepcw_model.onnx")
                          ?? throw new InvalidOperationException("model missing");
            var ms = new MemoryStream(); s.CopyTo(ms);
            var m = new DeepCwOrt(ms.ToArray());
            // one quick run: a broken runtime shows here and not in the middle of a contest
            m.Run(new float[200 * DeepCw.Bins], 200);
            DeepCw.Model = m; DeepCw.LoadError = null;
        }
        catch (Exception ex) { DeepCw.LoadError = ex.Message; }
        }
    }
}
