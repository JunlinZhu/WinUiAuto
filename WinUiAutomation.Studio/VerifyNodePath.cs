using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WinUiAutomation.Runtime;

namespace WinUiAutomation.Studio
{
    public class VerifyNodePath
    {
        static Thread s_threadVerify = null;
        static CancellationTokenSource s_playbackCancellation;
        static Task<PlaybackResult> s_playbackTask;

        static string s_strPathToVerify;

        public static Task<PlaybackResult> StartVerifyThread(Action<PlaybackTaskResult> taskCompleted = null, bool initializeAutomation = false)
        {
            if (s_threadVerify?.IsAlive == true)
            {
                return s_playbackTask;
            }

            s_playbackCancellation = new CancellationTokenSource();
            CancellationTokenSource playbackCancellation = s_playbackCancellation;
            var completion = new TaskCompletionSource<PlaybackResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            s_playbackTask = completion.Task;
            s_threadVerify = new Thread(() =>
            {
                try
                {
                    completion.SetResult(PlayRecordedUiTasks(playbackCancellation, taskCompleted, initializeAutomation));
                }
                catch (Exception exception)
                {
                    completion.SetException(exception);
                }
            });
            s_threadVerify.IsBackground = true;
            s_threadVerify.SetApartmentState(ApartmentState.STA);
            s_threadVerify.Start();
            return completion.Task;
        }

        public static void StopVerifyThread()
        {
            s_playbackCancellation?.Cancel();
        }

        public static void DoVerify(string nodePath)
        {
            s_strPathToVerify = NormalizeNodePathInput(nodePath);
            if (string.IsNullOrEmpty(s_strPathToVerify))
            {
                return;
            }

            var threadVerify = new Thread(DoVerifyThread);
            threadVerify.IsBackground = true;
            threadVerify.SetApartmentState(ApartmentState.STA);
            threadVerify.Start();
        }

        private static string NormalizeNodePathInput(string nodePath)
        {
            return string.IsNullOrWhiteSpace(nodePath) ? null : nodePath.Trim();
        }

        private static void DoVerifyThread()
        {
            if (string.IsNullOrEmpty(s_strPathToVerify))
            {
                return;
            }

            RECT rect = new RECT();
            var elementState = new StringBuilder(NativeMethods.BUFFERSIZE);
            UiAutoLib.LocateUiByPath(s_strPathToVerify, true, ref rect, elementState, elementState.Capacity);
            if (rect.Right > rect.Left)
            {
                UiAutoLib.FlashRect(ref rect, 0, 255, 0, 5000, 5);
            }
            else
            {
            }
        }

        internal static PlaybackOptions CreatePlaybackOptions() => new PlaybackOptions
        {
            LocateRetry = new RetryPolicy { MaxAttempts = 8, Delay = TimeSpan.FromMilliseconds(1000) },
            MaximumTaskDelay = TimeSpan.Zero,
            InterTaskDelay = TimeSpan.FromMilliseconds(250),
            PostActionDelay = TimeSpan.Zero
        };

        private static PlaybackResult PlayRecordedUiTasks(CancellationTokenSource playbackCancellation, Action<PlaybackTaskResult> taskCompleted, bool initializeAutomation)
        {
            try
            {
                if (initializeAutomation)
                {
                    UiAutoLib.Init();
                }

                List<RecordedUiTask> recordedTasks;
                lock (RecordedUiTask.s_lockRecordedUi)
                {
                    recordedTasks = new List<RecordedUiTask>(RecordedUiTask.s_listRecordedUi);
                }

                var tasks = new List<AutomationTask>(recordedTasks.Count);
                foreach (RecordedUiTask task in recordedTasks)
                {
                    tasks.Add(task.ToAutomationTask(MainWindow.OmitName, MainWindow.OmitClassName, MainWindow.OmitAutoId));
                }

                IProgress<PlaybackProgress> progress = MainWindow.s_mainWin == null
                    ? null
                    : new Progress<PlaybackProgress>(update => MainWindow.ScrollToTask(recordedTasks[update.Index]));
                var playback = new AutomationPlayback(UiAutoLib.Automation);
                return playback.Play(tasks, CreatePlaybackOptions(), progress: progress, cancellationToken: playbackCancellation.Token, taskCompleted: taskCompleted);
            }
            finally
            {
                try
                {
                    if (initializeAutomation)
                    {
                        UiAutoLib.UnInit();
                    }
                }
                finally
                {
                    MainWindow.FinishedPlaying();
                    if (ReferenceEquals(s_playbackCancellation, playbackCancellation))
                    {
                        s_threadVerify = null;
                        s_playbackCancellation = null;
                    }
                    playbackCancellation.Dispose();
                }
            }
        }
    }
}