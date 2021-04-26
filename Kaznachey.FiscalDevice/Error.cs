using SkiData.FiscalDevices;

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
