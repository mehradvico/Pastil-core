using Microsoft.EntityFrameworkCore;

namespace Persistence.Context
{
    internal static class CacheUpdateDateConfiguration
    {
        internal static void Configure(ModelBuilder modelBuilder)
        {
            // Dates are read back after the database trigger executes, including inserts.
            // Keep the established server-local DateTime convention of Product/Category/Brand.
            foreach (var entityType in new System.Type[]
            {
                typeof(Entities.Entities.Banner),
                typeof(Entities.Entities.BaseDetail),
                typeof(Entities.Entities.Detail),
                typeof(Entities.Entities.StaticPage),
                typeof(Entities.Entities.Gallery),
                typeof(Entities.Entities.GalleryItem),
                typeof(Entities.Entities.StoryGroup),
                typeof(Entities.Entities.StoryItem),
                typeof(Entities.Entities.Category),
                typeof(Entities.Entities.Brand),
                typeof(Entities.Entities.Post),
                typeof(Entities.Entities.PostFile),
                typeof(Entities.Entities.PostPicture),
                typeof(Entities.Entities.Feature),
                typeof(Entities.Entities.FeatureItem),
                typeof(Entities.Entities.Pet),
                typeof(Entities.Entities.PetBreed),
                typeof(Entities.Entities.PetBreedCharacteristic),
                typeof(Entities.Entities.Code),
                typeof(Entities.Entities.CodeGroup),
                typeof(Entities.Entities.WeekDay),
                typeof(Entities.Entities.Product),
                typeof(Entities.Entities.ProductItem),
                typeof(Entities.Entities.ProductPicture),
                typeof(Entities.Entities.ProductFile),
                typeof(Entities.Entities.ProductFeatureValue),
                typeof(Entities.Entities.Variety),
                typeof(Entities.Entities.VarietyItem),
                typeof(Entities.Entities.Store),
                typeof(Entities.Entities.Assistance),
                typeof(Entities.Entities.AssistanceGroup),
                typeof(Entities.Entities.AssistanceQuestionnaire),
                typeof(Entities.Entities.ServiceCatalogField.Expertise),
                typeof(Entities.Entities.ClinicField.Clinic),
                typeof(Entities.Entities.ClinicField.ClinicType),
                typeof(Entities.Entities.ClinicField.ClinicService),
                typeof(Entities.Entities.ClinicField.ClinicServicePackage),
                typeof(Entities.Entities.ClinicField.ClinicServicePackagePicture),
                typeof(Entities.Entities.ClinicField.ClinicPicture),
                typeof(Entities.Entities.CoachField.Coach),
                typeof(Entities.Entities.CoachField.CoachService),
                typeof(Entities.Entities.CoachField.CoachServicePackage),
                typeof(Entities.Entities.CoachField.CoachServicePackagePicture),
                typeof(Entities.Entities.CoachField.CoachPicture),
                typeof(Entities.Entities.GroomerField.Groomer),
                typeof(Entities.Entities.GroomerField.GroomerService),
                typeof(Entities.Entities.GroomerField.GroomerServicePackage),
                typeof(Entities.Entities.GroomerField.GroomerServicePackagePicture),
                typeof(Entities.Entities.GroomerField.GroomerPicture),
                typeof(Entities.Entities.PansionField.Pansion),
                typeof(Entities.Entities.PansionField.PansionPicture),
                typeof(Entities.Entities.SchoolField.School),
                typeof(Entities.Entities.SchoolField.SchoolCourse),
                typeof(Entities.Entities.SchoolField.SchoolCourseSession),
                typeof(Entities.Entities.SchoolField.SchoolCourseVideo),
                typeof(Entities.Entities.SchoolField.SchoolPicture),
                typeof(Entities.Entities.ConsultationPackage),
                typeof(Entities.Entities.ProviderField.SubscriptionPlan),
                typeof(Entities.Entities.ClinicField.ClinicServicePackageType),
                typeof(Entities.Entities.CoachField.CoachServicePackageType),
                typeof(Entities.Entities.ProviderField.Provider),
                typeof(Entities.Entities.ProviderField.ProviderRole),
                typeof(Entities.Entities.ClinicField.ClinicTime),
                typeof(Entities.Entities.CoachField.CoachTime),
                typeof(Entities.Entities.GroomerField.GroomerTime),
                typeof(Entities.Entities.ClinicField.ClinicZone),
                typeof(Entities.Entities.CoachField.CoachZone),
                typeof(Entities.Entities.GroomerField.GroomerZone),
                typeof(Entities.Entities.Picture),
                typeof(Entities.Entities.File),
                typeof(Entities.Entities.ContactUsGroup),
                typeof(Entities.Entities.Country),
                typeof(Entities.Entities.State),
                typeof(Entities.Entities.LocationField.City),
                typeof(Entities.Entities.Neighborhood),
                typeof(Entities.Entities.LocationField.Park),
                typeof(Entities.Entities.LocationField.ParkPicture),
                typeof(Entities.Entities.ReminderCycle),
                typeof(Entities.Entities.ReminderType),
            })
            {
                var entity = modelBuilder.Entity(entityType);
                entity.Property("UpdateDate")
                    .HasDefaultValueSql("SYSDATETIME()")
                    .ValueGeneratedOnAddOrUpdate();
                entity.ToTable(table => table.UseSqlOutputClause(false));
            }
        }
    }
}
