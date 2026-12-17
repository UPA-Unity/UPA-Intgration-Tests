using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.PathTracing.Lightmapping;
using UnityEngine.Rendering;
using UnityEngine.Rendering.UnifiedRayTracing;

namespace UnityEditor.PathTracing.LightBakerBridge
{
    internal sealed class LightmapWriter : IDisposable
    {
        delegate NativeArray<byte> EncodeNativeArrayToR2D(NativeArray<byte> input, GraphicsFormat format, uint width, uint height, uint rowBytes);

        const GraphicsFormat ReadbackFormat = GraphicsFormat.R32G32B32A32_SFloat;

        readonly EncodeNativeArrayToR2D _encodeToR2D = FindR2DEncoder();
        readonly Thread _writerThread;
        readonly SemaphoreSlim _encodeRequested = new(0, 1);
        readonly ManualResetEventSlim _slotFree = new(true);

        Texture2D _slot;
        NativeArray<byte> _slotPixels;
        uint _slotWidth;
        uint _slotHeight;
        string _slotPath;
        bool _slotInUse;
        volatile string _writeFailure;
        bool _writeFailureLogged;
        volatile bool _disposing;
        byte[] _encodedBlack;
        int _encodedBlackWidth;
        int _encodedBlackHeight;

        public LightmapWriter()
        {
            _writerThread = new Thread(WriterThreadLoop) { Name = "Lightmap writer", IsBackground = true };
            _writerThread.Start();
        }

        public bool Write(CommandBuffer cmd, RenderTexture renderTex, IntegratedOutputType integratedOutputType, int lightmapIndex, string folderPath) =>
            Write(cmd, renderTex, LightmapIntegrationHelpers.IntegratedOutputTypeToComponentName(integratedOutputType), lightmapIndex, folderPath);

        public bool Write(CommandBuffer cmd, RenderTexture renderTex, string outputType, int lightmapIndex, string folderPath)
        {
            if (!WaitForPendingWrite())
                return false;

            try
            {
                Directory.CreateDirectory(folderPath);
            }
            catch (Exception e)
            {
                Debug.LogError($"Failed to create lightmap folder {folderPath}: {e.Message}");
                return false;
            }

            _slotPixels = ReadIntoSlot(cmd, renderTex);
            _slotInUse = true;
            _slotPath = LightmapIntegrationHelpers.BuildLightmapComponentPath(outputType, lightmapIndex, folderPath);
            _slotFree.Reset();
            _encodeRequested.Release();
            return true;
        }

        public bool WriteBlack(int width, int height, string outputType, int lightmapIndex, string folderPath)
        {
            string path = LightmapIntegrationHelpers.BuildLightmapComponentPath(outputType, lightmapIndex, folderPath);
            try
            {
                if (_encodedBlack == null || _encodedBlackWidth != width || _encodedBlackHeight != height)
                {
                    _encodedBlack = null;
                    using var black = new NativeArray<byte>(width * height * (int)GraphicsFormatUtility.GetBlockSize(ReadbackFormat), Allocator.Persistent, NativeArrayOptions.ClearMemory);
                    NativeArray<byte> encoded = _encodeToR2D(black, ReadbackFormat, (uint)width, (uint)height, 0);
                    bool encodedValid = encoded.IsCreated && encoded.Length > 0;
                    if (encodedValid)
                        _encodedBlack = encoded.ToArray();
                    if (encoded.IsCreated)
                        encoded.Dispose();
                    if (!encodedValid)
                    {
                        Debug.LogError($"Failed to encode lightmap {path}.");
                        return false;
                    }
                    _encodedBlackWidth = width;
                    _encodedBlackHeight = height;
                }

                Directory.CreateDirectory(folderPath);
                File.WriteAllBytes(path, _encodedBlack);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"Failed to write lightmap {path}: {e.Message}");
                return false;
            }
        }

        public bool ReadPixels(CommandBuffer cmd, RenderTexture renderTex, out NativeArray<Vector4> pixels)
        {
            pixels = default;
            if (!WaitForPendingWrite())
                return false;

            pixels = ReadIntoSlot(cmd, renderTex).Reinterpret<Vector4>(sizeof(byte));
            return true;
        }

        NativeArray<byte> ReadIntoSlot(CommandBuffer cmd, RenderTexture renderTex)
        {
            GraphicsHelpers.Flush(cmd);
            EnsureSlotMatches(renderTex);

            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = renderTex;
            _slot.ReadPixels(new Rect(0, 0, renderTex.width, renderTex.height), 0, 0, false);
            RenderTexture.active = previousActive;
            return _slot.GetPixelData<byte>(0);
        }

        public bool WaitForPendingWrite()
        {
            if (_slotInUse)
            {
                _slotFree.Wait();
                _slotInUse = false;
            }

            if (_writeFailure == null)
                return true;

            if (!_writeFailureLogged)
            {
                Debug.LogError(_writeFailure);
                _writeFailureLogged = true;
            }
            return false;
        }

        void EnsureSlotMatches(RenderTexture renderTex)
        {
            bool slotMatches = _slot != null &&
                _slot.width == renderTex.width &&
                _slot.height == renderTex.height;
            if (slotMatches)
                return;

            ReleaseSlot();
            _slot = new Texture2D(renderTex.width, renderTex.height, ReadbackFormat, TextureCreationFlags.DontInitializePixels)
            {
                name = "LightmapWriter slot",
                hideFlags = HideFlags.HideAndDontSave
            };
            _slotWidth = (uint)renderTex.width;
            _slotHeight = (uint)renderTex.height;
        }

        void WriterThreadLoop()
        {
            while (true)
            {
                _encodeRequested.Wait();
                if (_disposing)
                    return;

                try
                {
                    EncodeAndWriteSlot();
                }
                catch (Exception e)
                {
                    _writeFailure = $"Failed to write lightmap {_slotPath}: {e.Message}";
                }
                _slotFree.Set();
            }
        }

        void EncodeAndWriteSlot()
        {
            NativeArray<byte> encoded = _encodeToR2D(_slotPixels, ReadbackFormat, _slotWidth, _slotHeight, 0);
            try
            {
                if (!encoded.IsCreated || encoded.Length == 0)
                {
                    _writeFailure = $"Failed to encode lightmap {_slotPath}.";
                    return;
                }

                using (var file = new FileStream(_slotPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    file.Write(encoded.AsReadOnlySpan());
                }
            }
            finally
            {
                if (encoded.IsCreated)
                    encoded.Dispose();
            }
        }

        static EncodeNativeArrayToR2D FindR2DEncoder()
        {
            EncodeNativeArrayToR2D encoder = null;
#if ENABLE_IMAGECONVERSION_MODULE
            MethodInfo encodeMethod = typeof(ImageConversion).GetMethod("EncodeNativeArrayToR2DInternal", BindingFlags.Static | BindingFlags.NonPublic);
            encoder = (EncodeNativeArrayToR2D)Delegate.CreateDelegate(typeof(EncodeNativeArrayToR2D), encodeMethod.MakeGenericMethod(typeof(byte)));
#endif
            Debug.Assert(encoder != null, "Lightmaps cannot be written without the Image Conversion module.");
            return encoder;
        }

        void ReleaseSlot()
        {
            _slotPixels = default;
            if (_slot != null)
            {
                CoreUtils.Destroy(_slot);
                _slot = null;
            }
        }

        public void Dispose()
        {
            WaitForPendingWrite();
            _disposing = true;
            _encodeRequested.Release();
            _writerThread.Join();
            ReleaseSlot();
            _encodeRequested.Dispose();
            _slotFree.Dispose();
        }
    }
}
