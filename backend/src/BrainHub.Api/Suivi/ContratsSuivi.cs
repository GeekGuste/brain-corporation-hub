namespace BrainHub.Api.Suivi;

public sealed record DemandeConnexion(string? Identifiant, string? MotDePasse);

public sealed record EtatSession(bool Connecte);

/// <summary>
/// Une inscription telle que la page de suivi l'affiche.
///
/// AUCUNE donnee de carte : il n'y en a pas en base, et il n'y en aura jamais
/// (CLAUDE.md §6 et §15).
///
/// Le barreau requis figure ici parce que c'est la raison d'etre de la page :
/// le gestionnaire constitue les groupes a la main a partir de lui. Le systeme
/// ne nomme jamais un avocat, il indique un barreau (CLAUDE.md §6).
/// </summary>
public sealed record InscriptionSuivie(
    Guid Id,
    DateTimeOffset? DateValidation,
    string Nom,
    string Prenom,
    string Email,
    string? Telephone,
    string StatutResidence,
    string CategorieCode,
    string CategorieFamille,
    string? SousCategorie,
    string? PrecisionAutreSituation,
    string Departement,
    string Prefecture,
    string TribunalJudiciaire,
    string BarreauRequis,
    string? PaysResidenceActuelle,
    DateOnly? DateArriveePrevisionnelle,
    string? CommuneOuCodePostalProjete,
    bool? FormationSuivie);

public sealed record DemandePresence(bool? Suivie);

/// <summary>
/// Les inscriptions bloquees au statut « en attente de paiement ».
///
/// Elles n'apparaissent pas dans la liste, et c'est voulu : ce sont des
/// paniers abandonnes. Mais leur nombre, lui, doit etre visible : si le
/// webhook Stripe cesse d'arriver, des paiements REELS s'accumulent ici sans
/// que rien ne le signale, et le gestionnaire voit une page vide.
///
/// « DepuisHeures » est l'anciennete de la plus vieille. Un panier abandonne
/// de ce matin n'a rien d'anormal ; une ligne de trois jours dit qu'une
/// mecanique est cassee.
/// </summary>
public sealed record InscriptionsEnAttente(int Nombre, double? DepuisHeures);
