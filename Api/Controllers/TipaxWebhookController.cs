using Application.Services.Order.ShippingSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Controllers
{
    [ApiController]
    [AllowAnonymous]
    [Route("api/webhooks/tipax")]
    public sealed class TipaxWebhookController : ControllerBase
    {
        private readonly TipaxShipmentService _shipments;
        private readonly ShippingOptions _options;

        public TipaxWebhookController(TipaxShipmentService shipments, IOptions<ShippingOptions> options)
        {
            _shipments = shipments;
            _options = options.Value;
        }

        [HttpPost]
        [RequestSizeLimit(65536)]
        public async Task<IActionResult> Receive(CancellationToken cancellationToken)
        {
            var secret = _options.Tipax.WebhookSecret;
            if (string.IsNullOrWhiteSpace(secret) ||
                !AuthenticationHeaderValue.TryParse(Request.Headers["Authorization"].ToString(), out var auth) ||
                !string.Equals(auth.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(auth.Parameter) ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(auth.Parameter)), SHA256.HashData(Encoding.UTF8.GetBytes(secret))))
                return Unauthorized();
            try
            {
                using var document = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
                var callback = TipaxCallback.Parse(document.RootElement);
                if (callback == null) return BadRequest();
                if (!await _shipments.ApplyCallbackAsync(callback, cancellationToken)) return StatusCode(503);
                return Ok();
            }
            catch (JsonException) { return BadRequest(); }
        }
    }
}
