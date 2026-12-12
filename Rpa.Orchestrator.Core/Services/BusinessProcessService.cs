using System;
using System.Collections.Generic;
using System.Linq;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Core.Services
{
    /// <summary>CRUD бизнес-процессов с привязкой к роботу из реестра.</summary>
    public sealed class BusinessProcessService
    {
        private readonly BusinessProcessStore _processes;
        private readonly RobotStore _robots;

        public BusinessProcessService(IAppDataStore store)
        {
            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            _processes = new BusinessProcessStore(store);
            _robots = new RobotStore(store);
        }

        public IReadOnlyList<BusinessProcess> GetAll()
        {
            return _processes.GetAll();
        }

        public bool Create(BusinessProcess process, out string error)
        {
            if (!Validate(process, out error))
            {
                return false;
            }

            process.Id = Guid.NewGuid().ToString("N");
            process.Enabled = true;
            process.CreatedAt = DateTimeOffset.UtcNow;
            FillRobotSnapshot(process);

            List<BusinessProcess> processes = new List<BusinessProcess>(_processes.GetAll());
            processes.Add(process);
            _processes.Save(processes);

            error = null;
            return true;
        }

        public bool Update(BusinessProcess process, out string error)
        {
            if (process == null || string.IsNullOrWhiteSpace(process.Id))
            {
                error = "бизнес-процесс не задан";
                return false;
            }

            if (!Validate(process, out error))
            {
                return false;
            }

            List<BusinessProcess> processes = new List<BusinessProcess>(_processes.GetAll());
            int index = processes.FindIndex(p => string.Equals(p.Id, process.Id, StringComparison.Ordinal));

            if (index < 0)
            {
                error = "бизнес-процесс с идентификатором «" + process.Id + "» не найден";
                return false;
            }

            FillRobotSnapshot(process);
            processes[index] = process;
            _processes.Save(processes);

            error = null;
            return true;
        }

        public bool Remove(string id, out string error)
        {
            List<BusinessProcess> processes = new List<BusinessProcess>(_processes.GetAll());
            int removed = processes.RemoveAll(p => string.Equals(p.Id, id, StringComparison.Ordinal));

            if (removed == 0)
            {
                error = "бизнес-процесс с идентификатором «" + id + "» не найден";
                return false;
            }

            _processes.Save(processes);
            error = null;
            return true;
        }

        private bool Validate(BusinessProcess process, out string error)
        {
            if (process == null)
            {
                error = "бизнес-процесс не задан";
                return false;
            }

            if (string.IsNullOrWhiteSpace(process.Name))
            {
                error = "укажите название бизнес-процесса";
                return false;
            }

            if (string.IsNullOrWhiteSpace(process.RobotId))
            {
                error = "укажите робота бизнес-процесса";
                return false;
            }

            bool robotExists = _robots.GetAll().Any(r => string.Equals(r.Id, process.RobotId, StringComparison.Ordinal));

            if (!robotExists)
            {
                error = "робот с идентификатором «" + process.RobotId + "» не найден";
                return false;
            }

            error = null;
            return true;
        }

        private void FillRobotSnapshot(BusinessProcess process)
        {
            RobotDefinition robot = _robots.GetAll()
                .FirstOrDefault(r => string.Equals(r.Id, process.RobotId, StringComparison.Ordinal));

            if (robot == null)
            {
                return;
            }

            process.RobotName = robot.Name;

            if (string.IsNullOrWhiteSpace(process.RobotPath))
            {
                process.RobotPath = robot.SourcePath;
            }
        }
    }
}
