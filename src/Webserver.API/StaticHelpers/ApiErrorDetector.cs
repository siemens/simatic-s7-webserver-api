// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using System;

namespace Siemens.Simatic.S7.Webserver.API.StaticHelpers
{
    internal static class ApiErrorDetector
    {
        /// <summary>
        /// True if the exception reports an error response of the PLC: the response checker throws either an <see cref="ApiException"/>
        /// or a dedicated exception (e.g. <see cref="UnauthorizedAccessException"/> for "Permission denied") wrapping the <see cref="ApiException"/>.
        /// </summary>
        internal static bool IsApiError(Exception exception)
            => exception is ApiException || exception?.InnerException is ApiException;
    }
}
