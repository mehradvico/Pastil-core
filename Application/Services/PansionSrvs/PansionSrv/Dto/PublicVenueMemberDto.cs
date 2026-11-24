using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.PansionSrvs.PansionSrv.Dto
{
    public class PublicVenueMemberDto
    {
        public long Id { get; set; }
        public PublicVenueMemberUserDto User { get; set; }
    }

    public class PublicVenueMemberUserDto
    {
        public long Id { get; set; }
        public string FullName { get; set; }
        public string Expertise { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
