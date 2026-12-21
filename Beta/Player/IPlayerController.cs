using System;
using System.Collections.Generic;

namespace VideoKioskSync {
    public interface IPlayerController {
        StatusResponse GetStatus();
        void Play();
        void OpenStandby();
        void Pause();
        void Stop();
        void PlayNext();
        void PlayPrevious();
        void PlayFile(string filePath);
        void SetMuted(bool muted);
        bool ChangeFolder(string folderPath);
        string GetCurrentFolder();
        List<string> GetPlaylistFiles();
        void SetTargetDisplay(int displayIndex);
        byte[] CaptureScreenshot();
        void ShowEmergencyAlert(EmergencyAlertRequest alert);
        void ClearEmergencyAlert();
        EmergencyAlertRequest GetActiveAlert();
        List<EmergencyAlertRequest> GetQueuedAlerts();
        void ReloadPlaylistRules();
    }
}
