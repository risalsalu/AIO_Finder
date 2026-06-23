using System;
using System.ComponentModel.DataAnnotations;

namespace LocalLeadAi.Application.DTOs.Lead;

public class CreateLeadRequest
{
    [Required]
    public Guid BusinessId { get; set; }
}
