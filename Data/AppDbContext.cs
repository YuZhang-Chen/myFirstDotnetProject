using Microsoft.EntityFrameworkCore;

namespace myFirstDotnetProject.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Phase 2 將在此設定研究任務、資料來源與報告之資料表結構與索引。
    }
}
