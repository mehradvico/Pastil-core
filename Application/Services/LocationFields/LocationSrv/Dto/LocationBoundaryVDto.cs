using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.LocationFields.LocationSrv.Dto
{
    public class LocationBoundaryVDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long Id { get; set; }
        public string Name { get; set; }
        public Geometry Boundary { get; set; }
    }
}
