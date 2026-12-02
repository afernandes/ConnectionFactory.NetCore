using System.ComponentModel.DataAnnotations.Schema;

namespace ConnectionFactory.Tests;

public class RegistroComCodigo
{
    [Column("codigo")]
    public long Id { get; set; }
}
