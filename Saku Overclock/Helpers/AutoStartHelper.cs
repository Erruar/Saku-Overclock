using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32.TaskScheduler;
using Saku_Overclock.Shared.Contracts;

namespace Saku_Overclock.Helpers;

internal abstract class AutoStartHelper
{
    private const string TaskName = "Saku Overclock";
    private const string TaskDescription = "An awesome ryzen laptop overclock utility for those who want real performance! Autostart Saku Overclock application task";
    private const string TaskAuthor = "Sakura Serzhik";

    private static readonly IAppSettingsService AppSettings = App.GetService<IAppSettingsService>();

    /// <summary>
    ///     Check autostart task and fix it if needed
    /// </summary>
    public static void AutoStartCheckAndFix()
    {
        if (AppSettings.AutostartType is 1 or 2)
        {
            try
            {
                using var taskService = new TaskService();
                var executablePath = GetExecutablePath();

                if (IsTaskValid(taskService.GetTask(TaskName), executablePath))
                {
                    return; // Task valid
                }

                CreateStartupTask(taskService, executablePath);
            }
            catch (Exception ex)
            {
                LogHelper.LogError(ex); // Autostart must never crash the app
            }
        }
        else
        {
            // If autostart disabled - just remove existing task
            RemoveStartupTask();
        }
    }

    /// <summary>
    ///     Create autostart task in task service
    /// </summary>
    public static void SetStartupTask()
    {
        try
        {
            using var taskService = new TaskService();
            CreateStartupTask(taskService, GetExecutablePath());
        }
        catch (Exception ex)
        {
            LogHelper.LogError(ex);
        }
    }

    /// <summary>
    ///     Remove autostart task from task service
    /// </summary>
    public static void RemoveStartupTask()
    {
        try
        {
            using var taskService = new TaskService();
            if (taskService.GetTask(TaskName) != null)
            {
                taskService.RootFolder.DeleteTask(TaskName, false);
            }
        }
        catch (Exception ex)
        {
            LogHelper.LogError(ex);
        }
    }

    /// <summary>
    ///     Get installed app path
    /// </summary>
    /// <returns>Path to Saku Overclock.exe</returns>
    private static string GetExecutablePath()
    {
        return Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SakuOverclock.exe");
    }

    /// <summary>
    ///     Get current user name in DOMAIN\User format
    /// </summary>
    private static string GetCurrentUserName()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.Name;
    }

    /// <summary>
    ///     Validate task in task service
    /// </summary>
    /// <returns>Validation result</returns>
    private static bool IsTaskValid(Microsoft.Win32.TaskScheduler.Task? task, string expectedPath)
    {
        if (task == null)
        {
            return false;
        }

        var definition = task.Definition;

        // Old elevated task from the monolith must not pass validation
        if (definition.Principal.RunLevel != TaskRunLevel.LUA)
        {
            return false;
        }

        // Trigger must be bound to the current user
        if (definition.Triggers.Count == 0 ||
            definition.Triggers[0] is not LogonTrigger trigger ||
            !string.Equals(trigger.UserId, GetCurrentUserName(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Check file path
        if (definition.Actions.Count == 0 ||
            definition.Actions[0] is not ExecAction execAction)
        {
            return false;
        }

        return execAction.Path.Equals(expectedPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Create autostart task in task service
    /// </summary>
    private static void CreateStartupTask(TaskService taskService, string executablePath)
    {
        var userName = GetCurrentUserName();
        var taskDefinition = taskService.NewTask();

        // Main task info
        taskDefinition.RegistrationInfo.Description = TaskDescription;
        taskDefinition.RegistrationInfo.Author = TaskAuthor;
        taskDefinition.RegistrationInfo.Version = new Version("1.0.0");

        // Run as current user without elevation
        taskDefinition.Principal.UserId = userName;
        taskDefinition.Principal.LogonType = TaskLogonType.InteractiveToken;
        taskDefinition.Principal.RunLevel = TaskRunLevel.LUA;

        // Trigger: when the current user logs on
        taskDefinition.Triggers.Add(new LogonTrigger { Enabled = true, UserId = userName });

        // Action: start executable
        taskDefinition.Actions.Add(new ExecAction(executablePath));

        // Advanced settings
        taskDefinition.Settings.DisallowStartIfOnBatteries = false; // Allow start from battery (fix for old bug)
        taskDefinition.Settings.StopIfGoingOnBatteries = false;
        taskDefinition.Settings.AllowDemandStart = true;
        taskDefinition.Settings.StartWhenAvailable = true;
        taskDefinition.Settings.AllowHardTerminate = false;
        taskDefinition.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;
        taskDefinition.Settings.ExecutionTimeLimit = TimeSpan.Zero;
        taskDefinition.Settings.Priority = ProcessPriorityClass.Normal;

        // Register task (CreateOrUpdate overwrites, no need to delete first)
        taskService.RootFolder.RegisterTaskDefinition(
            TaskName,
            taskDefinition,
            TaskCreation.CreateOrUpdate,
            userName,
            null,
            TaskLogonType.InteractiveToken
        );
    }
}