using System;
using System.Collections.Generic;

using RPA.Orchestrator.Contracts.Packages;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Core.Services
{
    /// <summary>CRUD реестра роботов; регистрация из пакета <c>robot.zip</c>.</summary>
    public sealed class RobotRegistryService
    {
        private readonly RobotStore _robots;
        private readonly SettingsStore _settings;

        public RobotRegistryService(IAppDataStore store)
        {
            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            _robots = new RobotStore(store);
            _settings = new SettingsStore(store);
        }

        public IReadOnlyList<RobotDefinition> GetAll()
        {
            return _robots.GetAll();
        }

        public bool RegisterFromPackage(string pathToZip, out RobotDefinition robot, out string error)
        {
            robot = null;

            if (!RobotPackageReader.TryOpen(pathToZip, out RobotPackage package, out error))
            {
                return false;
            }

            OrchestratorSettings settings = _settings.Get();

            var definition = new RobotDefinition
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = string.IsNullOrWhiteSpace(package.Manifest.Name) ? package.Id : package.Manifest.Name,
                SourceKind = RobotSourceKind.Package,
                SourcePath = package.PackagePath,
                PackageId = package.Id,
                PackageVersion = package.Version,
                PackageHash = package.PackageSha256,
                TimeoutSeconds = settings.DefaultTimeoutSeconds,
                Enabled = true,
                CreatedAt = DateTimeOffset.UtcNow
            };

            definition.DefaultArguments = CollectInputArguments(package.Manifest.Arguments);

            List<RobotDefinition> robots = new List<RobotDefinition>(_robots.GetAll());
            robots.Add(definition);
            _robots.Save(robots);

            robot = definition;
            error = null;
            return true;
        }

        public bool Update(RobotDefinition robot, out string error)
        {
            if (robot == null || string.IsNullOrWhiteSpace(robot.Id))
            {
                error = "робот не задан";
                return false;
            }

            List<RobotDefinition> robots = new List<RobotDefinition>(_robots.GetAll());
            int index = robots.FindIndex(r => string.Equals(r.Id, robot.Id, StringComparison.Ordinal));

            if (index < 0)
            {
                error = "робот с идентификатором «" + robot.Id + "» не найден";
                return false;
            }

            robots[index] = robot;
            _robots.Save(robots);

            error = null;
            return true;
        }

        public bool Remove(string id, out string error)
        {
            List<RobotDefinition> robots = new List<RobotDefinition>(_robots.GetAll());
            int removed = robots.RemoveAll(r => string.Equals(r.Id, id, StringComparison.Ordinal));

            if (removed == 0)
            {
                error = "робот с идентификатором «" + id + "» не найден";
                return false;
            }

            _robots.Save(robots);
            error = null;
            return true;
        }

        private static Dictionary<string, string> CollectInputArguments(List<RobotPackageArgument> arguments)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);

            if (arguments == null)
            {
                return result;
            }

            foreach (RobotPackageArgument argument in arguments)
            {
                if (argument == null || string.IsNullOrWhiteSpace(argument.Name))
                {
                    continue;
                }

                if (string.Equals(argument.Direction, "In", StringComparison.OrdinalIgnoreCase))
                {
                    result[argument.Name] = argument.DefaultValue ?? string.Empty;
                }
            }

            return result;
        }
    }
}
