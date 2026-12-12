using System.Collections.Generic;
using System.Runtime.Serialization;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    [DataContract]
    public sealed class RobotsFile
    {
        public RobotsFile()
        {
            Robots = new List<RobotDefinition>();
        }

        [DataMember(Name = "robots")]
        public List<RobotDefinition> Robots { get; set; }
    }

    [DataContract]
    public sealed class SchedulesFile
    {
        public SchedulesFile()
        {
            Schedules = new List<Schedule>();
        }

        [DataMember(Name = "schedules")]
        public List<Schedule> Schedules { get; set; }
    }

    [DataContract]
    public sealed class RunsFile
    {
        public RunsFile()
        {
            Runs = new List<RunRecord>();
        }

        [DataMember(Name = "runs")]
        public List<RunRecord> Runs { get; set; }
    }

    [DataContract]
    public sealed class QueueFile
    {
        public QueueFile()
        {
            Queue = new List<QueueItem>();
        }

        [DataMember(Name = "queue")]
        public List<QueueItem> Queue { get; set; }
    }

    [DataContract]
    public sealed class BusinessProcessesFile
    {
        public BusinessProcessesFile()
        {
            BusinessProcesses = new List<BusinessProcess>();
        }

        [DataMember(Name = "businessProcesses")]
        public List<BusinessProcess> BusinessProcesses { get; set; }
    }

}
