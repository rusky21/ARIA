namespace Aria.Additive.Contracts;

public sealed record MdnsScopeDescriptor(Guid ScopeId,string NetworkLabel,DateTimeOffset CreatedAt,DateTimeOffset ExpiresAt,bool Fixture);
public sealed record MdnsState(MdnsScopeDescriptor? Scope,Guid? ActiveBrowseId);
public sealed record MdnsBrowseRequest(Guid ScopeId,Guid BrowseId);
public sealed record MdnsCancelRequest(Guid BrowseId);
public sealed record MdnsAdoptRequest(Guid ScopeId,Guid BrowseId,Guid CandidateId);
public sealed record MdnsCandidate(Guid CandidateId,string Address,int Port,string Protocol,DateTimeOffset ExpiresAt);
public sealed record MdnsBrowseReport(Guid ScopeId,Guid BrowseId,string Status,DateTimeOffset StartedAt,DateTimeOffset CompletedAt,
    bool Fixture,MdnsCandidate[] Candidates,int ReceivedDatagrams,int RejectedDatagrams,int SentQueries,bool PhysicalIdentityConfirmed,bool CanStartPrint);
