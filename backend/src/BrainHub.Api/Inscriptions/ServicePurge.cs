using BrainHub.Domain.Inscriptions;
using BrainHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrainHub.Api.Inscriptions;

/// <summary>
/// Purge periodique des inscriptions restees « en attente de paiement »
/// (CLAUDE.md §9).
///
/// Ces lignes sont des paniers abandonnes : un visiteur a rempli le formulaire
/// puis n'a pas paye. Elles portent des donnees personnelles sensibles par
/// nature, et la minimisation RGPD ne se limite pas a ce qu'on collecte, elle
/// porte aussi sur ce qu'on garde (CLAUDE.md §6 et §15).
///
/// Seules les inscriptions NON confirmees sont concernees. Une inscription
/// confirmee n'est jamais touchee ici : sa suppression est une action manuelle
/// de la page de suivi (§5.7).
///
/// LE DELAI PAR DEFAUT EST PASSE DE 48 HEURES A UNE SEMAINE, et ce n'est pas
/// du confort : 48 heures etait une faute.
///
/// Stripe rejoue un webhook en echec pendant TROIS JOURS. Avec une retention
/// de deux jours, une livraison qui aboutissait a la soixantieme heure ne
/// trouvait plus sa ligne : l'inscription etait deja supprimee, le paiement
/// reste encaisse chez Stripe, et le stagiaire n'existait plus nulle part. La
/// retention doit donc depasser la fenetre de rejeu de Stripe, pas l'inverse.
///
/// Une semaine laisse en plus le temps a un humain de s'apercevoir d'une
/// panne, d'y remedier et de rejouer les evenements a la main. C'est
/// exactement ce qui manquait le 13 novembre 2026, quand le webhook de preprod
/// a ete bloque pendant des semaines sans que rien ne le signale.
///
/// Le cout de cette prolongation est reel et assume : des donnees sensibles de
/// personnes qui n'ont jamais paye restent cinq jours de plus. Il reste tres
/// loin des trois ans que la politique de confidentialite du client autorise
/// pour une demande non suivie d'inscription, et la minimisation reste
/// respectee : la ligne part toute seule, sans intervention.
/// </summary>
public sealed class ServicePurge(
    IServiceProvider fournisseur,
    IConfiguration configuration,
    TimeProvider horloge,
    ILogger<ServicePurge> journal) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken annulation)
    {
        var heuresDeRetention = configuration.GetValue<int?>("Purge:HeuresAvantSuppression") ?? 168;
        var heuresEntreDeuxPassages = configuration.GetValue<int?>("Purge:HeuresEntreDeuxPassages") ?? 6;

        if (heuresDeRetention <= 0)
        {
            journal.LogInformation("Purge desactivee par la configuration.");
            return;
        }

        // Un premier passage au demarrage serait fait pendant que l'application
        // applique ses migrations et charge ses referentiels. On laisse passer
        // la mise en route.
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), horloge, annulation);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!annulation.IsCancellationRequested)
        {
            try
            {
                await PurgerAsync(heuresDeRetention, annulation);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Une purge qui echoue ne doit jamais arreter l'application ni
                // empecher le passage suivant.
                journal.LogError(exception, "La purge des inscriptions a echoue.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(heuresEntreDeuxPassages), horloge, annulation);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task PurgerAsync(int heuresDeRetention, CancellationToken annulation)
    {
        using var portee = fournisseur.CreateScope();
        var contexte = portee.ServiceProvider.GetRequiredService<BrainHubDbContext>();

        var limite = horloge.GetUtcNow().AddHours(-heuresDeRetention);

        var supprimees = await contexte.Inscriptions
            .Where(inscription =>
                inscription.Statut != StatutInscription.Confirmee
                && inscription.DateSoumission < limite)
            .ExecuteDeleteAsync(annulation);

        // Les traces d'evenements Stripe ne servent qu'a l'idempotence. Stripe
        // cesse de rejouer bien avant un mois : au-dela, les garder n'apporte
        // rien et fait grossir la table indefiniment.
        var tracesSupprimees = await contexte.EvenementsStripeTraites
            .Where(trace => trace.DateTraitement < horloge.GetUtcNow().AddDays(-30))
            .ExecuteDeleteAsync(annulation);

        if (supprimees > 0 || tracesSupprimees > 0)
        {
            journal.LogInformation(
                "Purge : {Inscriptions} inscription(s) non payee(s) de plus de {Heures} h, "
                + "{Traces} trace(s) d'evenement de plus de 30 jours",
                supprimees,
                heuresDeRetention,
                tracesSupprimees);
        }
    }
}
