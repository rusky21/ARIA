using System.Globalization;
using System.Text.RegularExpressions;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

// Host-only capsule. Its native dialog receives a detached display snapshot, not write authority in JSON.
public sealed class HostEquipmentReview
{
    internal EquipmentReviewRequest Request { get; }
    internal long Tick { get; }
    private readonly EquipmentPassport snapshot;
    public DiscoveryTargetDescriptor Target { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public bool Fixture { get; }
    public EquipmentPassport Passport => snapshot with { Facts=snapshot.Facts.Select(f=>f with {Evidence=f.Evidence.ToArray()}).ToArray() };
    internal HostEquipmentReview(EquipmentReviewRequest request,DiscoveryTargetDescriptor target,EquipmentPassport passport,DateTimeOffset at,DateTimeOffset expires,long tick,bool fixture)
    {Request=request;Target=target;snapshot=passport;CreatedAt=at;ExpiresAt=expires;Tick=tick;Fixture=fixture;}
}
public sealed record EquipmentReviewSelection(bool Acknowledged,EquipmentFactInput[] Changes);

public static partial class EquipmentReviewFields
{
    public const string OperatorSource="operator-review";
    public static EquipmentFactValue Nozzle(string? input)
    {
        var text=input?.Trim();
        if(text is not {Length:>0 and <=16}||!Decimal().IsMatch(text)||
            !double.TryParse(text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)||number is <=0 or >10)
            throw new PolicyException("EQUIPMENT_REVIEW_INPUT","Укажите диаметр сопла больше 0 и до 10 мм, например 0,4.");
        return new(null,number);
    }
    public static EquipmentFactValue Material(string? input)
    {
        var text=input?.Trim().ToLowerInvariant();
        if(text is not {Length:>0 and <=100}||!char.IsAsciiLetterOrDigit(text[0])||!text.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.'))
            throw new PolicyException("EQUIPMENT_REVIEW_INPUT","Укажите код материала латиницей: буквы, цифры, дефис, точка или подчёркивание.");
        return new(text,null);
    }
    [GeneratedRegex("^[0-9]{1,2}([.,][0-9]{1,3})?$",RegexOptions.CultureInvariant)]
    private static partial Regex Decimal();
}

public sealed partial class DiscoveryWorkspace
{
    private HostEquipmentReview? review;
    private bool reviewRevoked;
    private int reviews;
    public static readonly TimeSpan ReviewLifetime=TimeSpan.FromMinutes(2);
    public HostEquipmentReview BeginReview(EquipmentReviewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock(sync){
            RequireIdle();
            var passport=Passport(new(request.ScopeId,request.TargetId));
            if(request.ExpectedGeneration<=0||passport.Generation!=request.ExpectedGeneration)throw ReviewStale();
            if(reviews>=64)throw new PolicyException("EQUIPMENT_REVIEW_QUOTA","Достигнут лимит уточнений паспорта за сеанс.");
            var now=clock.GetUtcNow();var expires=now+ReviewLifetime;if(expires>scope!.ExpiresAt)expires=scope.ExpiresAt;
            review=new(request,scope.Targets.Single(t=>t.TargetId==request.TargetId),passport,now,expires,clock.GetTimestamp(),scope.Fixture);
            reviewRevoked=false;reviews++;return review;
        }
    }
    public void EndReview(HostEquipmentReview lease)
    {lock(sync){if(ReferenceEquals(review,lease)){review=null;reviewRevoked=false;}}}
    public EquipmentPassport CommitReview(HostEquipmentReview lease,EquipmentReviewSelection input)
    {
        lock(sync){
            if(lease is null||!ReferenceEquals(review,lease))throw ReviewStale();
            try{
                ObjectDisposedException.ThrowIf(disposed,this);
                var current=Passport(new(lease.Request.ScopeId,lease.Request.TargetId));
                var now=clock.GetUtcNow();var age=clock.GetElapsedTime(lease.Tick,clock.GetTimestamp());
                if(reviewRevoked||active is not null||now<lease.CreatedAt||now>=lease.ExpiresAt||age<TimeSpan.Zero||
                    age>=lease.ExpiresAt-lease.CreatedAt||current.Generation!=lease.Request.ExpectedGeneration)throw ReviewStale();
                if(input is null||!input.Acknowledged||input.Changes is not {Length:>0 and <=2}||
                    input.Changes.Any(f=>f is null||f.Key is not ("nozzle-diameter-mm" or "loaded-material-id")))
                    throw new PolicyException("EQUIPMENT_REVIEW_INPUT","Выберите поля и подтвердите проверку сведений об оборудовании.");
                // Values originate from native controls. Store validation still applies atomically; no peer evidence is removed.
                facts.Observe(lease.Request.TargetId,EquipmentReviewFields.OperatorSource,EquipmentFactEvidenceKind.OperatorConfirmation,++observationSequence,input.Changes);
                return facts.Read(lease.Request.TargetId);
            }finally{review=null;reviewRevoked=false;}
        }
    }
    private static PolicyException ReviewStale()=>new("EQUIPMENT_REVIEW_STALE","Паспорт, сеть или срок проверки изменились. Обновите сведения и откройте окно заново.");
}
