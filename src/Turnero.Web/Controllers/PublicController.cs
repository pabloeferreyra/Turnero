using Microsoft.AspNetCore.Cors;

namespace Turnero.Web.Controllers;

[ApiController]
[Route("TurnsPublic")]
[AllowAnonymous]
[RequestSizeLimit(16_384)]
public sealed class PublicController(
    IPublicTurnBookingService bookingService,
    ITurnstileVerificationService turnstileVerification) : Controller
{
    [HttpGet("/api/public/turns/medics")]
    [AllowAnonymous]
    [EnableCors("PublicTurnClient")]
    public async Task<IActionResult> GetMedics()
    {
        var medics = await bookingService.GetMedicsAsync();
        return Ok(medics.Select(medic => new PublicMedicResponse(medic.Id, medic.Name)));
    }

    [HttpGet("/api/public/turns/availability")]
    [AllowAnonymous]
    [EnableCors("PublicTurnClient")]
    public async Task<IActionResult> GetAvailability(Guid medicId, DateOnly date)
    {
        if (!ModelState.IsValid || medicId == Guid.Empty || date == default)
        {
            return BadRequest(new { error = "Verifica el profesional y la fecha." });
        }

        var times = await bookingService.GetAvailableTimesAsync(medicId, date);
        return Ok(times.Select(time => new PublicTimeResponse(time.Id, time.Time)));
    }

    [HttpPost("/api/public/turns")]
    [AllowAnonymous]
    [EnableCors("PublicTurnClient")]
    [EnableRateLimiting("PublicTurnCreation")]
    [Consumes("application/json")]
    [RequestSizeLimit(16_384)]
    public async Task<IActionResult> Create([FromBody] CreatePublicTurnRequest? request)
    {
        if (request is null || !ModelState.IsValid)
        {
            return BadRequest(new { error = "Los datos del turno no son válidos." });
        }

        if (string.IsNullOrWhiteSpace(request.Name)
            || request.MedicId == Guid.Empty
            || request.TimeId == Guid.Empty
            || !DateOnly.TryParseExact(request.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)
            || date < DateOnly.FromDateTime(DateTime.Today))
        {
            return BadRequest(new { error = "Verifica los datos y la fecha del turno." });
        }

        var turnstileToken = HttpContext?.Request.Headers["X-Turnstile-Token"].FirstOrDefault();
        var verification = await turnstileVerification.VerifyAsync(
            turnstileToken,
            HttpContext?.RequestAborted ?? CancellationToken.None);
        if (!verification.IsAllowed)
        {
            return verification.IsUnavailable
                ? StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    error = "No pudimos validar la solicitud en este momento. Intentá nuevamente en unos minutos."
                })
                : BadRequest(new { error = "No pudimos verificar la validación de seguridad. Volvé a intentarlo." });
        }

        var turn = new Turn
        {
            Name = request.Name.Trim(),
            Dni = request.Dni,
            MedicId = request.MedicId,
            DateTurn = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            TimeId = request.TimeId,
            SocialWork = request.SocialWork?.Trim(),
            Reason = request.Reason?.Trim(),
            Phone = request.Phone
        };
        var result = await bookingService.CreateAsync(turn, date);
        return result switch
        {
            PublicTurnBookingResult.Created => Ok(new { message = "Turno creado correctamente." }),
            PublicTurnBookingResult.InvalidTime => BadRequest(new { error = "El horario seleccionado no existe." }),
            PublicTurnBookingResult.Unavailable => Conflict(new { error = "Ese horario ya no está disponible." }),
            _ => throw new InvalidOperationException("Resultado de reserva desconocido.")
        };
    }
}
