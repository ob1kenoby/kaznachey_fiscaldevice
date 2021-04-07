using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SkiData.FiscalDevices;
using System.Diagnostics;

namespace Kaznachey.FiscalDevice
{
    class Error
    {
        public SkiDataErrorCode ErrorCode
        {
            get { return errorCode; }
        }

        private readonly SkiDataErrorCode errorCode;

        public Error(SkiDataErrorCode sdErrorCode)
        {
            this.errorCode = sdErrorCode;
        }
    }
}
