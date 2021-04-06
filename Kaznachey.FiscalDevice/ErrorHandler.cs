using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SkiData.FiscalDevices;
using System.Diagnostics;

namespace Kaznachey.FiscalDevice
{
    class ErrorHandler
    {
        private KaznacheyDevice kaznacheyDevice;
        private FiscalPrinter fiscalPrinter;

        public ErrorHandler(KaznacheyDevice _kaznacheyDevice, FiscalPrinter _fiscalPrinter)
        {
            this.kaznacheyDevice = _kaznacheyDevice;
            this.fiscalPrinter = _fiscalPrinter;
        }

    }
}
