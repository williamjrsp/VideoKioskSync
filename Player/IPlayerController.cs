using System;
using System.Collections.Generic;

namespace VideoKioskSync {
    public interface IPlayerController {
        StatusResponse GetStatus();
        void Play();
        void Pause();
        void Stop();
        void PlayNext();
        void PlayPrevious();
        void PlayFile(string filePath);
        void SetMuted(bool muted);
        bool ChangeFolder(string folderPath);
        string GetCurrentFolder();
        List<string> GetPlaylistFiles();
    }
}
