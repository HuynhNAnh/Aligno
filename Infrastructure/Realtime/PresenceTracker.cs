using System.Collections.Concurrent;

namespace Aligno.Infrastructure.Realtime;

public record OnlineUserInfo(Guid UserId, string FullName, string? AvatarUrl);

public class PresenceTracker
{
    // projectId -> (connectionId -> OnlineUserInfo)
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, OnlineUserInfo>> _projectConnections = new();
    // connectionId -> set of projectIds
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, byte>> _connectionProjects = new();

    public IReadOnlyList<OnlineUserInfo> JoinProject(Guid projectId, string connectionId, OnlineUserInfo user)
    {
        var projMap = _projectConnections.GetOrAdd(projectId, _ => new ConcurrentDictionary<string, OnlineUserInfo>());
        projMap[connectionId] = user;

        var connMap = _connectionProjects.GetOrAdd(connectionId, _ => new ConcurrentDictionary<Guid, byte>());
        connMap[projectId] = 0;

        return GetOnlineUsers(projectId);
    }

    public IReadOnlyList<OnlineUserInfo> LeaveProject(Guid projectId, string connectionId)
    {
        if (_projectConnections.TryGetValue(projectId, out var projMap))
        {
            projMap.TryRemove(connectionId, out _);
            if (projMap.IsEmpty)
            {
                _projectConnections.TryRemove(projectId, out _);
            }
        }

        if (_connectionProjects.TryGetValue(connectionId, out var connMap))
        {
            connMap.TryRemove(projectId, out _);
            if (connMap.IsEmpty)
            {
                _connectionProjects.TryRemove(connectionId, out _);
            }
        }

        return GetOnlineUsers(projectId);
    }

    public Dictionary<Guid, IReadOnlyList<OnlineUserInfo>> Disconnect(string connectionId)
    {
        var affected = new Dictionary<Guid, IReadOnlyList<OnlineUserInfo>>();
        if (_connectionProjects.TryRemove(connectionId, out var projects))
        {
            foreach (var projectId in projects.Keys)
            {
                if (_projectConnections.TryGetValue(projectId, out var projMap))
                {
                    projMap.TryRemove(connectionId, out _);
                    if (projMap.IsEmpty)
                    {
                        _projectConnections.TryRemove(projectId, out _);
                    }
                }
                affected[projectId] = GetOnlineUsers(projectId);
            }
        }

        return affected;
    }

    public IReadOnlyList<OnlineUserInfo> GetOnlineUsers(Guid projectId)
    {
        if (!_projectConnections.TryGetValue(projectId, out var projMap))
        {
            return [];
        }

        return projMap.Values
            .GroupBy(u => u.UserId)
            .Select(g => g.First())
            .OrderBy(u => u.FullName)
            .ToList();
    }

    public int GetTotalActiveConnections() => _connectionProjects.Count;
}
