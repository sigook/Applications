using Covenant.Common.Entities.Chats;
using Covenant.Common.Entities.Requests;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace Covenant.Infrastructure.Configurations.Chats;

public class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("ChatConversations");
        builder.HasKey(k => k.Id);
        builder.Property(x => x.ResumeFileName).HasMaxLength(100);
        builder.HasMany(x => x.Messages).WithOne().HasForeignKey(x => x.ChatConversationId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Request>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.SetNull);
    }
}
