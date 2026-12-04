using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace CarRepair
{
    [DisallowMultipleComponent, RequireComponent(typeof(ServiceVehicle))]
    public sealed class RepairTask : MonoBehaviour
    {
        public enum Step { OpenHood, RemoveCover, InstallCover, CloseHood, Complete }

        public UnityEvent OnHoodOpened = new UnityEvent();
        public UnityEvent OnCoverRemoved = new UnityEvent();
        public UnityEvent OnCoverInstalled = new UnityEvent();
        public UnityEvent OnHoodClosed = new UnityEvent();
        public UnityEvent OnTaskComplete = new UnityEvent();
        public event Action StateChanged;

        public Step Current { get; private set; } = Step.OpenHood;
        public bool IsComplete => Current == Step.Complete;
        PartSocket socket;
        PartSocket Socket => socket != null ? socket : (socket = GetComponentInChildren<PartSocket>(true));

        PartAudio sounds;
        float elapsed;
        int initialErrors, installAttempts, completedFrame;
        public string ResultText { get; private set; }

        void OnEnable()
        {
            if (!sounds) sounds=GetComponent<PartAudio>();
        }

        void Start() { initialErrors=sounds ? sounds.ErrorCount : 0; }

        void Update()
        {
            if (!IsComplete) { elapsed+=Time.deltaTime; return; }
            var right=UnityEngine.InputSystem.XR.XRController.rightHand;
            if (Time.frameCount>completedFrame && right!=null &&
                right.TryGetChildControl<ButtonControl>("primaryButton")?.wasPressedThisFrame==true)
                ResetJob();
        }

        internal void RecordInstallAttempt() => installAttempts++;

        internal static string FormatResult(float seconds,int errors,int attempts)
        {
            int total=Mathf.FloorToInt(seconds);
            string fit=attempts==0 ? "In-place repair" : (attempts==1 ? "First fit: yes" : "First fit: no");
            return $"Time {total/60:00}:{total%60:00}    Errors {errors}    {fit}";
        }

        public void ResetJob()
        {
            if (!isActiveAndEnabled) return;
            Socket?.ResetState();
            GetComponent<ServiceVehicle>().ResetValveCoverJob();
            Current=Step.OpenHood;
            ResultText=null;
            elapsed=0;
            installAttempts=0;
            initialErrors=sounds ? sounds.ErrorCount : 0;
            StateChanged?.Invoke();
        }

        public bool AllowsHood(bool open)
        {
            if (IsComplete) return true;
            return open ? Current == Step.OpenHood :
                Current == Step.CloseHood && Socket != null && Socket.HasReplacement;
        }

        public void HoodChanged(bool open)
        {
            if (open && Current == Step.OpenHood)
            {
                Advance(Step.RemoveCover, OnHoodOpened);
            }
            else if (!open && Current == Step.CloseHood && Socket != null && Socket.HasReplacement)
            {
                ResultText=FormatResult(elapsed,(sounds ? sounds.ErrorCount : 0)-initialErrors,installAttempts);
                completedFrame=Time.frameCount;
                Advance(Step.Complete, OnHoodClosed);
                GetComponent<PartAudio>()?.PlayComplete();
                OnTaskComplete.Invoke();
            }
        }

        public void TryRemoveCover()
        {
            if (Current == Step.RemoveCover && Socket != null && Socket.DamagedCoverCleared)
                Advance(Step.InstallCover, OnCoverRemoved);
        }

        public void TryInstallCover()
        {
            if (Current == Step.InstallCover && Socket != null && Socket.HasReplacement)
                Advance(Step.CloseHood, OnCoverInstalled);
        }

        public void ReplacementRemoved()
        {
            if (Current == Step.CloseHood && Socket != null && !Socket.HasReplacement)
            {
                Current = Step.InstallCover;
                StateChanged?.Invoke();
            }
        }

        void Advance(Step next, UnityEvent signal)
        {
            Current = next;
            signal.Invoke();
            StateChanged?.Invoke();
        }
    }
}
