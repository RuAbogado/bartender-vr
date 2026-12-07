using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Order board. Shows the order of the most urgent waiting customer and validates deliveries.
/// Without a customer spawner in the scene it falls back to the old fixed order cycle.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderOrderManager : MonoBehaviour
{
    [SerializeField] TextMeshPro orderLabel;
    [SerializeField] TextMeshPro feedbackLabel;
    readonly float[] targets = { 0.35f, 0.55f, 0.75f, 0.45f };
    readonly string[] drinks = { "Limonada", "Atardecer", "Cóctel de la casa", "Refresco cítrico" };
    int orderIndex;
    int completed;
    string feedback = "";
    float lastSaid;
    float nextRefresh;

    void Start() => Refresh();

    void Update()
    {
        if (Time.time < nextRefresh) return;
        nextRefresh = Time.time + 0.2f;
        Refresh();
    }

    public const float HandOverRadius = 1.0f;

    /// <summary>The waiting customer closest to `point` (horizontally) within `radius`, or null.</summary>
    public static BartenderCustomer WaitingCustomerNear(Vector3 point, float radius)
    {
        var spawner = BartenderCustomerSpawner.Instance;
        if (spawner == null) return null;
        BartenderCustomer best = null;
        float bestDistance = radius * radius;
        foreach (var c in spawner.Customers)
        {
            if (c == null || !c.IsWaiting) continue;
            Vector3 d = c.transform.position - point; d.y = 0f;
            if (d.sqrMagnitude < bestDistance) { bestDistance = d.sqrMagnitude; best = c; }
        }
        return best;
    }

    /// <summary>
    /// Hand a drink straight to the customer it was let go next to (VR release or desktop E). Returns true when a
    /// customer was there and the delivery was handled (accepted, or rejected as the wrong drink).
    /// </summary>
    public bool TryHandTo(BartenderDrinkGlass glass)
    {
        if (glass == null || glass.IsEmpty || glass.IsTaken) return false;
        var customer = WaitingCustomerNear(glass.transform.position, HandOverRadius);
        return customer != null && TryComplete(glass, customer);
    }

    /// <summary>Returns true when the delivery was accepted (glass is emptied and refilled).</summary>
    public bool TryComplete(BartenderDrinkGlass glass, BartenderCustomer preferred = null)
    {
        var spawner = BartenderCustomerSpawner.Instance;
        var customer = preferred != null && preferred.IsWaiting ? preferred : spawner != null ? spawner.MostUrgent() : null;
        if (spawner != null && customer == null)
        {
            Refresh();
            return false;
        }

        float target = customer != null ? customer.TargetFill : targets[orderIndex];
        if (customer != null && customer.DrinkName == "Cerveza" && glass.GetComponent<BartenderBeerBottle>() == null)
        {
            BartenderGameManager.Instance?.RegisterMistake("La cerveza debe venir en su botella.");
            Say("Abre el refrigerador y entrega una botella.");
            return true;
        }
        if (customer != null && customer.DrinkName != "Cerveza" && glass.GetComponent<BartenderBeerBottle>() != null)
        {
            BartenderGameManager.Instance?.RegisterMistake("El cliente pidió una bebida en vaso.");
            return true;
        }
        if (customer != null && customer.DrinkName == "Sangría" && !glass.IsMixed)
        {
            Say("Falta mezclar la sangría con la cucharilla.");
            return false;
        }
        if (glass.Fill01 + 0.015f < target)
        {
            Refresh();
            return false;
        }

        // Wrong drink: the customer pushes it back. Costs points and the glass is emptied.
        if (customer != null && !BartenderDrinkMenu.Matches(glass.DrinkColor, customer.TargetColor))
        {
            BartenderGameManager.Instance?.RegisterMistake($"¡Eso no es {customer.DrinkName}!");
            glass.ResetDrink();
            Say($"Pidió {customer.DrinkName}: usa {customer.DrinkHint}.");
            Refresh();
            return true;   // consumed (the glass was emptied), so the serve pad does not retry it
        }

        completed++;
        string bonus = "";
        var game = BartenderGameManager.Instance;
        if (game != null)
        {
            // Quality: how close the pour is to the requested fill (overpouring is penalised too).
            float quality = 1f - Mathf.Clamp01(Mathf.Abs(glass.Fill01 - target) / 0.25f);
            float patience = customer != null ? customer.Patience01 : 1f;
            int points = game.RegisterOrderServed(quality, patience, customer != null ? customer.DrinkName : null);
            bonus = $" +{points} pts (combo x{game.Combo})";
        }
        if (customer != null) customer.Serve(glass);   // the customer takes the glass with the drink

        if (!glass.IsTaken) glass.ResetDrink();
        foreach (var bottle in FindObjectsByType<BartenderDrinkBottle>(FindObjectsSortMode.None))
            bottle.Refill();
        if (customer == null) orderIndex = (orderIndex + 1) % targets.Length;
        Say($"¡Pedido entregado!{bonus}");
        Refresh();
        return true;
    }

    // Messages go to the HUD alert (and to the 3D label if one is still wired).
    void Say(string text)
    {
        // The serve pad retries every physics frame while a glass sits on it: don't spam the same message.
        if (text == feedback && Time.unscaledTime < lastSaid + 2.5f) return;
        feedback = text;
        lastSaid = Time.unscaledTime;
        BartenderGameManager.Instance?.RaiseAlert(text);
    }

    void Refresh()
    {
        var spawner = BartenderCustomerSpawner.Instance;
        var customer = spawner != null ? spawner.MostUrgent() : null;
        if (orderLabel != null)
        {
            if (spawner == null)
                orderLabel.text = $"PEDIDO {completed + 1}\n{drinks[orderIndex]}\nLlena al {Mathf.RoundToInt(targets[orderIndex] * 100f)}% y entrega";
            else if (customer == null)
                orderLabel.text = "Esperando clientes...";
            else
            {
                int bars = Mathf.CeilToInt(customer.Patience01 * 5f);
                orderLabel.text = $"{(customer.IsDrunk ? "BORRACHO" : "CLIENTE")}\n{customer.DrinkName}\n({customer.DrinkHint})\nLlena al {Mathf.RoundToInt(customer.TargetFill * 100f)}%\nPaciencia {new string('#', bars)}{new string('-', 5 - bars)}";
            }
        }
        if (feedbackLabel != null) feedbackLabel.text = feedback;
    }
}
