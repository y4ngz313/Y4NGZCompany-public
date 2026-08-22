using System;
using System.Collections;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.Networking;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.Contracts.WasteDisposal
{
    /// <summary>Loads the supplied loose audio and owns all state-aware incinerator playback.</summary>
    internal sealed class WasteDisposalIncineratorAudio : MonoBehaviour
    {
        private const string AudioFolder = "WasteDisposal";
        private const double BurnLoopStartAfterSeconds = 0.60d;

        private AudioSource _idle;
        private AudioSource _burn;
        private AudioSource _oneShot;
        private AudioClip _idleLoop;
        private AudioClip _burnStart;
        private AudioClip _burnLoop;
        private AudioClip _complete;
        private AudioClip _buttonStart;
        private AudioClip _buttonStop;
        private AudioClip _doorOpenClip;
        private AudioClip _doorClose;
        private AudioClip _itemPlace1;
        private AudioClip _itemPlace2;
        private AudioClip _ember1;
        private AudioClip _ember2;
        private WasteDisposalIncineratorController.IncineratorState _state;
        private bool _hasState;
        private bool _doorIsOpen;
        private bool _hasDoorState;

        internal void Initialize(Transform socket)
        {
            transform.position = socket != null ? socket.position : transform.position;
            _idle = CreateSource("IdleLoop", loop: true, volume: 0.20f, maxDistance: 26f);
            _burn = CreateSource("BurnLoop", loop: true, volume: 0.58f, maxDistance: 42f);
            _oneShot = CreateSource("IncineratorCues", loop: false, volume: 0.78f, maxDistance: 40f);
            StartCoroutine(LoadAll());
        }

        internal void SetState(WasteDisposalIncineratorController.IncineratorState state)
        {
            bool transition = _hasState && _state != state;
            _state = state;
            _hasState = true;

            switch (state)
            {
                case WasteDisposalIncineratorController.IncineratorState.Loading:
                case WasteDisposalIncineratorController.IncineratorState.Paused:
                case WasteDisposalIncineratorController.IncineratorState.Malfunctioned:
                    StopBurn();
                    PlayIdle();
                    break;
                case WasteDisposalIncineratorController.IncineratorState.Burning:
                    StopIdle();
                    if (transition)
                        StartBurnTransition();
                    else
                        PlayBurnLoopNow();
                    break;
                case WasteDisposalIncineratorController.IncineratorState.Complete:
                    StopIdle();
                    StopBurn();
                    if (transition && _complete != null)
                        _oneShot.PlayOneShot(_complete, 0.9f);
                    break;
            }
        }

        internal void SetDoorOpen(bool open)
        {
            bool changed = _hasDoorState && _doorIsOpen != open;
            _doorIsOpen = open;
            _hasDoorState = true;
            if (!changed || _oneShot == null)
                return;
            AudioClip clip = open ? _doorOpenClip : _doorClose;
            if (clip != null) _oneShot.PlayOneShot(clip, 0.72f);
        }

        internal void PlayStartButton()
        {
            if (_buttonStart != null) _oneShot.PlayOneShot(_buttonStart, 0.85f);
        }

        internal void PlayStopButton()
        {
            if (_buttonStop != null) _oneShot.PlayOneShot(_buttonStop, 0.85f);
        }

        internal void PlayItemPlaced(int index)
        {
            AudioClip clip = index % 2 == 0 ? _itemPlace1 : _itemPlace2;
            if (clip != null) _oneShot.PlayOneShot(clip, 0.82f);
        }

        internal void PlayEmber(int index)
        {
            AudioClip clip = index % 2 == 0 ? _ember1 : _ember2;
            if (clip != null) _oneShot.PlayOneShot(clip, 0.68f);
        }

        private AudioSource CreateSource(string name, bool loop, float volume, float maxDistance)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(transform, false);
            AudioSource source = obj.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = maxDistance;
            source.volume = volume;
            return source;
        }

        private void PlayIdle()
        {
            if (_idle == null || _idleLoop == null || _idle.isPlaying)
                return;
            _idle.clip = _idleLoop;
            _idle.Play();
        }

        private void StopIdle()
        {
            if (_idle != null) _idle.Stop();
        }

        private void StartBurnTransition()
        {
            StopBurn();
            if (_burnStart != null)
                _oneShot.PlayOneShot(_burnStart, 0.92f);
            if (_burnLoop == null)
                return;
            _burn.clip = _burnLoop;
            _burn.PlayScheduled(AudioSettings.dspTime + (_burnStart != null ? BurnLoopStartAfterSeconds : 0.01d));
        }

        private void PlayBurnLoopNow()
        {
            if (_burn == null || _burnLoop == null || _burn.isPlaying)
                return;
            _burn.clip = _burnLoop;
            _burn.Play();
        }

        private void StopBurn()
        {
            if (_burn != null) _burn.Stop();
        }

        private IEnumerator LoadAll()
        {
            yield return LoadClip("idle_loop.wav", value => _idleLoop = value);
            yield return LoadClip("burn_start.wav", value => _burnStart = value);
            yield return LoadClip("burn_loop.wav", value => _burnLoop = value);
            yield return LoadClip("bake_complete.ogg", value => _complete = value);
            yield return LoadClip("button_start.ogg", value => _buttonStart = value);
            yield return LoadClip("button_stop.ogg", value => _buttonStop = value);
            yield return LoadClip("door_open.ogg", value => _doorOpenClip = value);
            yield return LoadClip("door_close.wav", value => _doorClose = value);
            yield return LoadClip("item_place_01.ogg", value => _itemPlace1 = value);
            yield return LoadClip("item_place_02.wav", value => _itemPlace2 = value);
            yield return LoadClip("ember_01.wav", value => _ember1 = value);
            yield return LoadClip("ember_02.wav", value => _ember2 = value);

            if (!_hasState)
                yield break;
            if (_state == WasteDisposalIncineratorController.IncineratorState.Burning)
                PlayBurnLoopNow();
            else if (_state == WasteDisposalIncineratorController.IncineratorState.Loading
                     || _state == WasteDisposalIncineratorController.IncineratorState.Paused
                     || _state == WasteDisposalIncineratorController.IncineratorState.Malfunctioned)
                PlayIdle();
        }

        private IEnumerator LoadClip(string fileName, Action<AudioClip> assign)
        {
            string path = ResolveAudioPath(fileName);
            if (string.IsNullOrEmpty(path))
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.WasteDisposal] Audio file missing: {fileName}");
                yield break;
            }

            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, GetAudioType(path)))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts.WasteDisposal] Failed loading '{fileName}': {request.error}");
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                    yield break;
                clip.name = "LGU_Incinerator_" + Path.GetFileNameWithoutExtension(fileName);
                assign?.Invoke(clip);
            }
        }

        private static AudioType GetAudioType(string path)
        {
            string extension = Path.GetExtension(path)?.ToLowerInvariant();
            if (extension == ".ogg") return AudioType.OGGVORBIS;
            if (extension == ".mp3") return AudioType.MPEG;
            return AudioType.WAV;
        }

        private static string ResolveAudioPath(string fileName)
        {
            string assemblyDir = Path.GetDirectoryName(typeof(ContractsBootstrap).Assembly.Location) ?? string.Empty;
            string[] candidates =
            {
                Path.Combine(assemblyDir, "ContractAudio", AudioFolder, fileName),
                Path.Combine(Paths.PluginPath, "Y4NGZCompany", "ContractAudio", AudioFolder, fileName),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZCompany", "ContractAudio", AudioFolder, fileName),
                Path.Combine(Paths.PluginPath, "ContractAudio", AudioFolder, fileName),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ContractAudio", AudioFolder, fileName),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            return null;
        }
    }
}
