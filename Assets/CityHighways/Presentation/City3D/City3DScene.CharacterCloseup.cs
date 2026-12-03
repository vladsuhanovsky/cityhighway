using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CityHighways.Presentation
{
    public enum CharacterCloseupFraming { Full, UpperBody, Head }

    /// <summary>Small independent city portrait window. Never changes the board camera,
    /// its projection, game input or global rendering settings.</summary>
    public sealed partial class City3DScene
    {
        Camera _characterCloseupCamera;
        RenderTexture _characterCloseupTexture;
        bool _characterCloseupRendered;
        float _characterCloseupYaw = float.NaN, _characterCloseupZoom = float.NaN;
        CharacterCloseupFraming _characterCloseupFraming;
        public bool CanCaptureCharacterPhoto => _characterCloseupRendered && _characterCloseupCamera != null &&
            _characterCloseupCamera.enabled && _characterCloseupTexture != null && _characterCloseupTexture.IsCreated() &&
            !Ui.ReducedMotion && TryGetProfilePedestrianPosition(out _);

        void CharacterCloseupRendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _characterCloseupCamera) _characterCloseupRendered = true;
        }

        public bool TryCaptureCharacterPhoto(out string path)
        {
            path = null;
            return CanCaptureCharacterPhoto && CharacterPhoto.TrySave(_characterCloseupTexture, out path);
        }

        public static bool TryNormalizeCharacterCloseup(float yaw, float zoom, out float angle, out float scale)
        {
            angle = 0f; scale = 1f;
            if (float.IsNaN(yaw) || float.IsInfinity(yaw) || float.IsNaN(zoom) || float.IsInfinity(zoom))
                return false;
            angle = yaw % 360f;
            if (angle < 0f) angle += 360f;
            if (angle >= 360f) angle = 0f;
            scale = Mathf.Clamp(zoom, .8f, 1.4f);
            return true;
        }

        // Preserve the original framing for existing callers.
        public static bool TryCharacterCloseupPose(Vector3 feet, float yaw, float zoom,
            out Vector3 position, out Quaternion rotation) =>
            TryCharacterCloseupPose(feet, yaw, zoom, CharacterCloseupFraming.Full, out position, out rotation);

        public static bool TryCharacterCloseupPose(Vector3 feet, float yaw, float zoom,
            CharacterCloseupFraming framing, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            if (!CharacterObservation.IsFinite(feet) ||
                !TryNormalizeCharacterCloseup(yaw, zoom, out var angle, out var scale)) return false;
            float targetHeight, baseDistance;
            switch (framing)
            {
                case CharacterCloseupFraming.Full: targetHeight = .55f; baseDistance = .042f; break;
                case CharacterCloseupFraming.UpperBody: targetHeight = .72f; baseDistance = .028f; break;
                case CharacterCloseupFraming.Head: targetHeight = .88f; baseDistance = .018f; break;
                default: return false;
            }
            var target = feet + Vector3.up * (CityProfileWalker.Height * targetHeight);
            float distance = baseDistance / scale;
            var offset = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, distance * .25f, distance);
            position = target + offset;
            rotation = Quaternion.LookRotation(-offset, Vector3.up);
            return CharacterObservation.IsFinite(position);
        }

        public bool TryShowCharacterCloseup(float yaw, float zoom, out RenderTexture texture) =>
            TryShowCharacterCloseup(yaw, zoom, CharacterCloseupFraming.Full, out texture);

        public bool TryShowCharacterCloseup(float yaw, float zoom, CharacterCloseupFraming framing, out RenderTexture texture)
        {
            texture = null;
            if (_root == null || _camera == null || !Application.isPlaying || Ui.ReducedMotion ||
                !TryGetProfilePedestrianPosition(out var feet) ||
                !TryNormalizeCharacterCloseup(yaw, zoom, out var angle, out var scale) ||
                !TryCharacterCloseupPose(feet, angle, scale, framing, out var position, out var rotation))
            { CloseCharacterCloseup(); return false; }
            try
            {
                if (_profileWalker == null || !_profileWalker.RefreshMotionForCloseup())
                {
                    RestoreProfileRoute();
                    _profileWalker?.Release();
                    _profileWalker = null;
                    _profileWalkerAttempted = true;
                    CloseCharacterCloseup();
                    return false;
                }
                if (_characterCloseupCamera == null || _characterCloseupTexture == null || !_characterCloseupTexture.IsCreated())
                {
                    CloseCharacterCloseup();
                    _characterCloseupTexture = new RenderTexture(384, 256, 24, RenderTextureFormat.ARGB32)
                    { name = "City character closeup", hideFlags = HideFlags.HideAndDontSave };
                    if (!_characterCloseupTexture.Create()) { CloseCharacterCloseup(); return false; }
                    var go = new GameObject("City character closeup camera");
                    go.transform.SetParent(_root.transform, false);
                    _characterCloseupCamera = go.AddComponent<Camera>();
                    _characterCloseupCamera.enabled = false;
                    _characterCloseupCamera.targetTexture = _characterCloseupTexture;
                    _characterCloseupCamera.clearFlags = CameraClearFlags.SolidColor;
                    _characterCloseupCamera.cullingMask = _camera.cullingMask & ~(1 << 31);
                    _characterCloseupCamera.nearClipPlane = .001f;
                    _characterCloseupCamera.farClipPlane = .35f;
                    _characterCloseupCamera.fieldOfView = 35f;
                    _characterCloseupCamera.aspect = 1.5f;
                    _characterCloseupCamera.allowHDR = false;
                    _characterCloseupCamera.allowMSAA = false;
                    var data = _characterCloseupCamera.GetUniversalAdditionalCameraData();
                    data.renderPostProcessing = false;
                    data.renderShadows = false;
                    if (_rendererIndex >= 0) data.SetRenderer(_rendererIndex);
                    RenderPipelineManager.endCameraRendering += CharacterCloseupRendered;
                }
                // A photo after an explicit camera change must wait for the
                // new frame, not export the previous framing. Route movement
                // alone does not invalidate the last completed rendered frame.
                if (_characterCloseupYaw != angle || _characterCloseupZoom != scale || _characterCloseupFraming != framing)
                {
                    _characterCloseupRendered = false;
                    _characterCloseupYaw = angle;
                    _characterCloseupZoom = scale;
                    _characterCloseupFraming = framing;
                }
                _characterCloseupCamera.backgroundColor = _camera.backgroundColor;
                _characterCloseupCamera.transform.SetPositionAndRotation(position, rotation);
                _profileWalker?.UpdateDetail(_camera, true);
                _characterCloseupCamera.enabled = true;
                texture = _characterCloseupTexture;
                return true;
            }
            catch (System.Exception ex)
            {
                CloseCharacterCloseup();
                Debug.LogWarning("Character closeup unavailable: " + ex.Message);
                return false;
            }
        }

        public void CloseCharacterCloseup()
        {
            RenderPipelineManager.endCameraRendering -= CharacterCloseupRendered;
            _characterCloseupRendered = false;
            _characterCloseupYaw = _characterCloseupZoom = float.NaN;
            _characterCloseupFraming = CharacterCloseupFraming.Full;
            if (_characterCloseupCamera != null)
            {
                _characterCloseupCamera.enabled = false;
                _characterCloseupCamera.targetTexture = null;
                Destroy(_characterCloseupCamera.gameObject);
            }
            if (_characterCloseupTexture != null)
            {
                _characterCloseupTexture.Release();
                Destroy(_characterCloseupTexture);
            }
            _characterCloseupCamera = null;
            _characterCloseupTexture = null;
        }
    }
}
